namespace ConstGenerics.Examples;

/// <summary>Uses its constant where C# asks for one.</summary>
public class Protocol<int Version>
{
    private const int Next = Version + 1;

    public string Compare(int other) => other switch
    {
        Version => "the same",
        Next => "one newer",
        < Version => "older",
        _ => "much newer",
    };
}
