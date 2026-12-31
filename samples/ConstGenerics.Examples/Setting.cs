using System;
using System.Collections.Generic;
using System.Globalization;

namespace ConstGenerics.Examples;

// Settings of an app, each with its name, type and default in one line. The default is a constant of the setting's own type,
// so 'Setting<int, "PORT", "eighty">' doesn't compile.

internal static class SettingExample
{
    public static void Run()
    {
        var settings = new ServerSettings();
        var source = new Dictionary<string, string> { ["PORT"] = "9000", ["GREETING"] = "Good morning", ["TIMEOUT"] = "soon" };
        foreach (ISetting setting in new ISetting[] { settings.Port, settings.Timeout, settings.IsVerbose, settings.Greeting, settings.Separator, settings.Retries })
        {
            setting.Load(source);
            Console.WriteLine(setting);
        }

        int port = settings.Port.Value;             // an int, without a cast
        Console.WriteLine($"Listening on port {port}");
    }
}

/// <summary>Constants of any type: a calculation with another constant, <c>default</c>, a <c>char</c>, a text and more.</summary>
public class ServerSettings
{
    private const int BasePort = 8000;

    public readonly Setting<int, "PORT", BasePort + 80> Port = new();
    public readonly Setting<double, "TIMEOUT", 2.5> Timeout = new();
    public readonly Setting<bool, "VERBOSE", false> IsVerbose = new();
    public readonly Setting<string, "GREETING", "Hello"> Greeting = new();
    public readonly Setting<char, "SEPARATOR", ';'> Separator = new();
    public readonly Setting<byte, "RETRIES", default> Retries = new();
}

public interface ISetting
{
    void Load(IReadOnlyDictionary<string, string> source);
}

public class Setting<T, string Name, T Default> : ISetting
    where T : IParsable<T>
{
    public T Value { get; private set; } = Default;

    public void Load(IReadOnlyDictionary<string, string> source)
    {
        if (source.TryGetValue(Name, out string? text) && T.TryParse(text, CultureInfo.InvariantCulture, out T? value))
        {
            Value = value;
        }
    }

    public override string ToString()
    {
        bool isDefault = EqualityComparer<T>.Default.Equals(Value, Default);
        return FormattableString.Invariant($"{Name} = {Value}{(isDefault ? " (default)" : "")}");
    }
}
