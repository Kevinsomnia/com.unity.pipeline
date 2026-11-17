using System.Collections.Generic;
using System.Reflection;

namespace Unity.Pipeline.Commands
{
    /// <summary>
    /// Interface for the command discovery mechanism, so the registry can be pointed at TypeCache
    /// or at the reflection fallback.
    /// </summary>
    interface ICommandDiscovery
    {
        /// <summary>
        /// Find all methods marked with CliGroupCommand or CliCommand attribute.
        /// </summary>
        /// <typeparam name="T">The attribute type to search for.</typeparam>
        /// <returns>The matching methods.</returns>
        IEnumerable<MethodInfo> GetMethodsWithAttribute<T>() where T : System.Attribute;
    }
}