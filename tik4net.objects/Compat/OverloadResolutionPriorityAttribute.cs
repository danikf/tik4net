#if !NET9_0_OR_GREATER
// netstandard2.0 has no System.Runtime.CompilerServices.OverloadResolutionPriorityAttribute. The compiler binds the
// attribute by name, not by assembly, so declaring it here gives a caller of the netstandard2.0 leg (C# 13 and later) the
// same overload resolution the net10.0 leg gets from the BCL.
namespace System.Runtime.CompilerServices
{
    /// <summary>The priority of a member in overload resolution; the default is 0 and a higher one wins.</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property,
                    AllowMultiple = false, Inherited = false)]
    internal sealed class OverloadResolutionPriorityAttribute : Attribute
    {
        /// <summary>Initializes the attribute with the priority.</summary>
        /// <param name="priority">The member's priority.</param>
        public OverloadResolutionPriorityAttribute(int priority) => Priority = priority;

        /// <summary>The member's priority.</summary>
        public int Priority { get; }
    }
}
#endif
