"""Resolve #if chains that mention UNITY_EDITOR, as if UNITY_EDITOR were always defined.

Usage: python resolve_editor_ifs.py <file.cs>...

Keeps each file's BOM and line endings. Stops on a condition it cannot simplify, so nothing
is guessed.
"""
import itertools
import re
import sys

DIRECTIVE_LINE = re.compile(r'^(\s*)#\s*(if|elif|else|endif)\b(.*)$')
SYMBOL_NAME = re.compile(r'[A-Za-z_][A-Za-z0-9_]*')
UTF8_BOM = b'\xef\xbb\xbf'


def evaluate_condition(condition, symbol_values):
    python_expr = condition.replace('&&', ' and ').replace('||', ' or ')
    python_expr = re.sub(r'!(?!=)', ' not ', python_expr)
    python_expr = SYMBOL_NAME.sub(
        lambda m: m.group(0) if m.group(0) in ('and', 'or', 'not') else str(symbol_values[m.group(0)]), python_expr)
    return eval(python_expr)


def simplify_condition(condition):
    """True/False when the condition is constant with UNITY_EDITOR defined, else the rewritten text."""
    condition = condition.split('//')[0].strip()
    if 'UNITY_EDITOR' not in condition:
        return condition
    other_symbols = sorted({s for s in SYMBOL_NAME.findall(condition) if s not in ('and', 'or', 'not')} - {'UNITY_EDITOR'})
    outcomes = {bool(evaluate_condition(condition, dict(zip(other_symbols, combo), UNITY_EDITOR=True)))
                for combo in itertools.product([False, True], repeat=len(other_symbols))}
    if len(outcomes) == 1:
        return outcomes.pop()
    conjuncts = [p.strip() for p in condition.split('&&')]
    if '||' not in condition and 'UNITY_EDITOR' in conjuncts:
        return ' && '.join(p for p in conjuncts if p != 'UNITY_EDITOR')
    sys.exit(f"cannot simplify: {condition}")


def resolve_chains(lines):
    out, i = [], 0
    while i < len(lines):
        m = DIRECTIVE_LINE.match(lines[i])
        if not m or m.group(2) != 'if':
            out.append(lines[i])
            i += 1
            continue
        # Branches of this chain as [indent, kind, condition, body lines]; nested chains stay in the body.
        branches, nesting_depth, j = [], 0, i
        while True:
            d = DIRECTIVE_LINE.match(lines[j])
            if d and nesting_depth == 0 and (j == i or d.group(2) in ('elif', 'else')):
                branches.append([d.group(1), d.group(2), d.group(3).strip(), []])
            elif d and nesting_depth == 0 and d.group(2) == 'endif':
                endif_line = lines[j]
                break
            else:
                if d and d.group(2) == 'if':
                    nesting_depth += 1
                elif d and d.group(2) == 'endif':
                    nesting_depth -= 1
                branches[-1][3].append(lines[j])
            j += 1
        for branch in branches:
            branch[3] = resolve_chains(branch[3])

        if not any('UNITY_EDITOR' in branch[2] for branch in branches):
            for indent, kind, condition, body in branches:
                out.append(f"{indent}#{kind}" + (f" {condition}" if condition else ''))
                out.extend(body)
            out.append(endif_line)
        else:
            live_branches = []
            for indent, kind, condition, body in branches:
                simplified = True if kind == 'else' else simplify_condition(condition)
                if simplified is False:
                    continue
                live_branches.append((indent, simplified, body))
                if simplified is True:
                    break
            if len(live_branches) == 1 and live_branches[0][1] is True:
                out.extend(live_branches[0][2])
            elif live_branches:
                for k, (indent, simplified, body) in enumerate(live_branches):
                    if simplified is True:
                        out.append(f"{indent}#else")
                    else:
                        out.append(f"{indent}#{'if' if k == 0 else 'elif'} {simplified}")
                    out.extend(body)
                out.append(endif_line)
        i = j + 1
    return out


for path in sys.argv[1:]:
    file_bytes = open(path, 'rb').read()
    has_bom = file_bytes.startswith(UTF8_BOM)
    source = file_bytes[len(UTF8_BOM):].decode('utf-8') if has_bom else file_bytes.decode('utf-8')
    uses_crlf = '\r\n' in source
    source = source.replace('\r\n', '\n')
    resolved_source = '\n'.join(resolve_chains(source.split('\n')))
    if resolved_source == source:
        continue
    if uses_crlf:
        resolved_source = resolved_source.replace('\n', '\r\n')
    open(path, 'wb').write((UTF8_BOM if has_bom else b'') + resolved_source.encode('utf-8'))
    print('resolved', path)
