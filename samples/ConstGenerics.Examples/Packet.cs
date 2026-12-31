using System;
using System.Buffers.Binary;
using System.Text;

namespace ConstGenerics.Examples;

// Messages for a device whose packets always have the same size. Each message says in its base class how many bytes it needs,
// a packet says it in its interface, and the radio only accepts messages that fill its packets. So a wrong size is an error
// in the editor, and not a packet that the device ignores.

internal static class PacketExample
{
    public static void Run()
    {
        var radio = new Radio<19>();                            // 19 bytes: 16 for the message, and 3 that each packet needs
        radio.Send(new DeviceName<15>("Test"));                 // a DeviceName<15> is a Payload<16>
        radio.Send(new Samples<8>([215, 214, 220]));            // and so is a Samples<8>

        var small = new Radio<8>();
        small.Send(new DeviceName<4>("Hall"));                  // a DeviceName<15> doesn't compile here
    }
}

/// <summary>Something that always has the same number of bytes.</summary>
public interface IFixedSize<int Size>
{
    void Write(Span<byte> target);

    byte[] ToBytes()
    {
        byte[] bytes = new byte[Size];
        Write(bytes);
        return bytes;
    }
}

/// <summary>The content of a packet.</summary>
public abstract class Payload<int Size>(char kind) : IFixedSize<Size>
{
    public char Kind => kind;

    public abstract void Write(Span<byte> target);
}

/// <summary>A calculation in a base class: one byte more than the text, for its length.</summary>
public class DeviceName<int MaxLength>(string name) : Payload<MaxLength + 1>('N')
{
    public override void Write(Span<byte> target) => target[0] = (byte)Encoding.UTF8.GetBytes(name, target[1..]);
}

/// <summary>Two bytes for each number.</summary>
public class Samples<int Count>(short[] values) : Payload<Count * 2>('S')
{
    public override void Write(Span<byte> target)
    {
        for (int i = 0; i < Math.Min(Count, values.Length); i++)
        {
            BinaryPrimitives.WriteInt16BigEndian(target[(i * 2)..], values[i]);
        }
    }
}

/// <summary>A calculation in an interface: a packet starts with two bytes and ends with a checksum.</summary>
public class Packet<int Size>(Payload<Size> payload) : IFixedSize<Size + 3>
{
    public void Write(Span<byte> target)
    {
        target[0] = 0x7E;
        target[1] = (byte)payload.Kind;
        payload.Write(target.Slice(2, Size));
        foreach (byte value in target[..^1])
        {
            target[^1] ^= value;
        }
    }
}

public class Radio<int PacketSize>
{
    /// <summary>A calculation in a constraint: what remains for the message.</summary>
    public void Send<T>(T message)
        where T : Payload<PacketSize - 3>
    {
        // The compiler knows that PacketSize - 3 + 3 is PacketSize.
        IFixedSize<PacketSize> packet = new Packet<PacketSize - 3>(message);
        Console.WriteLine($"{typeof(T).Name.Split('`')[0],-10} {Convert.ToHexString(packet.ToBytes())}");
    }
}
