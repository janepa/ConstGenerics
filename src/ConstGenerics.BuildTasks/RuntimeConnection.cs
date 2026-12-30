using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;

namespace ConstGenerics;

/// <summary>
/// Talks to the .NET runtime of another process of the same user, as the tools <c>dotnet-trace</c> and <c>dotnet-dump</c> do:
/// https://github.com/dotnet/diagnostics/blob/main/documentation/design-docs/ipc-protocol.md
/// </summary>
internal sealed class RuntimeConnection : IDisposable
{
    private const byte ProcessCommands = 0x04, GetProcessEnvironment = 0x02, ApplyStartupHook = 0x07;
    private const int HeaderSize = 20;

    private readonly NamedPipeClientStream _pipe;
    private readonly int _limit;

    private RuntimeConnection(int process, byte command, byte[] payload, int limit)
    {
        _limit = limit;
        _pipe = new NamedPipeClientStream(".", $"dotnet-diagnostic-{process}", PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            _pipe.Connect(limit);
            List<byte> message =
            [
                .. Encoding.ASCII.GetBytes("DOTNET_IPC_V1\0"), .. BitConverter.GetBytes((ushort)(HeaderSize + payload.Length)),
                ProcessCommands, command, 0, 0, .. payload,
            ];
            _pipe.Write(message.ToArray(), 0, message.Count);

            byte[] header = Read(HeaderSize);
            byte[] answer = Read(BitConverter.ToUInt16(header, 14) - HeaderSize);
            if (header[17] != 0)
            {
                throw new IOException($"The runtime of process {process} refused command {command}: 0x{(answer.Length >= 4 ? BitConverter.ToInt32(answer, 0) : 0):X8}");
            }
        }
        catch
        {
            _pipe.Dispose();
            throw;
        }
    }

    /// <summary>Has the runtime load an assembly and call its <c>StartupHook.Initialize</c>. Returns when that has returned.</summary>
    public static void RunStartupHook(int process, string assembly)
    {
        byte[] payload = [.. BitConverter.GetBytes(assembly.Length + 1), .. Encoding.Unicode.GetBytes(assembly + "\0")];
        new RuntimeConnection(process, ApplyStartupHook, payload, limit: 4000).Dispose();
    }

    /// <summary>An environment variable of the process, or null if it doesn't have it or doesn't answer.</summary>
    public static string? ReadVariable(int process, string name)
    {
        try
        {
            using var connection = new RuntimeConnection(process, GetProcessEnvironment, [], limit: 700);
            for (int count = connection.ReadNumber(); count > 0; count--)
            {
                string variable = Encoding.Unicode.GetString(connection.Read(connection.ReadNumber() * 2)).TrimEnd('\0');
                if (variable.StartsWith(name + "=", StringComparison.Ordinal))
                {
                    return variable.Substring(name.Length + 1);
                }
            }
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or AggregateException)
        {
            Log.Write($"environment of process {process}: {e.Message}");
        }

        return null;
    }

    public void Dispose() => _pipe.Dispose();

    private int ReadNumber() => BitConverter.ToInt32(Read(4), 0);

    private byte[] Read(int count)
    {
        var bytes = new byte[count];
        for (int i = 0; i < count;)
        {
            Task<int> read = _pipe.ReadAsync(bytes, i, count - i);
            if (!read.Wait(_limit))
            {
                throw new TimeoutException();
            }

            i += read.Result > 0 ? read.Result : throw new EndOfStreamException();
        }

        return bytes;
    }
}
