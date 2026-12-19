// Types missing from netstandard2.1.
// The compiler uses these internal definitions when the namespace and name match.
#if !NET6_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    // to receive the text of a lambda expression (x => x.Name)
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
    internal sealed class CallerArgumentExpressionAttribute : Attribute
    {
        public CallerArgumentExpressionAttribute(string parameterName) => ParameterName = parameterName;
        public string ParameterName { get; }
    }

    // to use init accessors
    internal static class IsExternalInit { }
}
#endif
