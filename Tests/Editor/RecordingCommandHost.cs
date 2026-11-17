using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Unity.Pipeline.Commands;

namespace Unity.Pipeline.Tests.Editor
{
    /// <summary>Lets a test call a command method directly and read back what it wrote.</summary>
    sealed class RecordingCommandHost : ICommandHost
    {
        public object Result { get; private set; }
        public List<object> Records { get; } = new List<object>();
        public List<string> LoggedErrors { get; } = new List<string>();

        public CommandContext Context => new CommandContext(this);

        IReadOnlyList<string> ICommandHost.Arguments => Array.Empty<string>();
        CancellationToken ICommandHost.CancellationToken => CancellationToken.None;

        void ICommandHost.WriteResult(object result) => Result = result;
        void ICommandHost.WriteRecord(object record) => Records.Add(record);

        void ICommandHost.Log(CommandLogLevel level, string message)
        {
            if (level == CommandLogLevel.Error)
                LoggedErrors.Add(message);
        }

        TextWriter ICommandHost.Writer(CommandStream stream) => TextWriter.Null;
        void ICommandHost.Write(CommandStream stream, ReadOnlySpan<byte> data) { }
        ValueTask<string> ICommandHost.ReadLineAsync() => new ValueTask<string>((string)null);
        ValueTask<int> ICommandHost.ReadAsync(Memory<byte> buffer) => new ValueTask<int>(0);
    }
}
