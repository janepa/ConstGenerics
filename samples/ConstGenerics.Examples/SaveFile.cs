using System;
using System.Buffers.Binary;

namespace ConstGenerics.Examples;

// A file format with several versions. The version is a constant, so it can be used where C# asks for one: in a 'const', in a
// pattern and in a 'case'. The code for each version is one class, and not a copy of it.

internal static class SaveFileExample
{
    public static void Run()
    {
        byte[] old = new SaveFile<1>().Write(level: 7, score: 1200);
        byte[] current = new SaveFile<3>().Write(level: 7, score: 5_000_000_000);
        Console.WriteLine($"Version 1: {old.Length} bytes, version 3: {current.Length} bytes");

        foreach (byte[] file in new[] { old, current })
        {
            Console.WriteLine(new SaveFile<3>().Read(file));
        }

        Console.WriteLine(new SaveFile<2>().Read(current));
    }
}

public class SaveFile<byte Version>
{
    private const int ScoreSize = Version >= 3 ? sizeof(long) : sizeof(int);
    private const int Size = 2 + ScoreSize;

    public byte[] Write(byte level, long score)
    {
        Span<byte> file = stackalloc byte[Size];
        file[0] = Version;
        file[1] = level;
        if (ScoreSize == sizeof(long))
        {
            BinaryPrimitives.WriteInt64LittleEndian(file[2..], score);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(file[2..], checked((int)score));
        }

        return file.ToArray();
    }

    /// <summary>Reads its own version and older ones.</summary>
    public string Read(ReadOnlySpan<byte> file) => file switch
    {
        [] or [_] => "The file is damaged",
        [Version, var level, .. var score] => $"Level {level}, score {ReadScore(score)}",
        [< Version, var level, .. var score] => $"Level {level}, score {ReadScore(score)}, from the old version {file[0]}",
        _ => $"Version {file[0]} is too new, please update",
    };

    private static long ReadScore(ReadOnlySpan<byte> bytes) => bytes.Length switch
    {
        sizeof(long) => BinaryPrimitives.ReadInt64LittleEndian(bytes),
        _ => BinaryPrimitives.ReadInt32LittleEndian(bytes),
    };
}
