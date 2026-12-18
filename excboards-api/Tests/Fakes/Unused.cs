using System.Reflection;

namespace Tests.Fakes;

// Stand-in for a dependency the test never touches: any call fails loudly.
public class Unused<T> : DispatchProxy where T : class
{
    public static T Instance { get; } = Create<T, Unused<T>>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        throw new InvalidOperationException($"{typeof(T).Name}.{targetMethod?.Name} was not expected in this test");
}
