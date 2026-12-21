using System.Text;

namespace DevCraft.Core.Automation;

/// <summary>
/// Reads the macOS <c>KERN_PROCARGS2</c> block: a 32-bit argument count, the executable path, NUL padding, then the
/// NUL-ended arguments (the program name first), then the environment.
/// </summary>
public static class ProcArgsParser
{
    public static ProcArgs? Parse(ReadOnlySpan<byte> block)
    {
        if (block.Length <= sizeof(int))
        {
            return null;
        }

        var count = BitConverter.ToInt32(block);
        var rest = block[sizeof(int)..];
        var end = rest.IndexOf((byte)0);
        if (end <= 0)
        {
            return null;
        }

        var path = Encoding.UTF8.GetString(rest[..end]);
        rest = rest[end..];
        var start = rest.IndexOfAnyExcept((byte)0);
        return new ProcArgs(path, start < 0 ? null : ReadArguments(rest[start..], count));
    }

    private static List<string>? ReadArguments(ReadOnlySpan<byte> strings, int count)
    {
        if (count <= 0)
        {
            return null;
        }

        var arguments = new List<string>();
        for (var index = 0; index < count; index++)
        {
            var end = strings.IndexOf((byte)0);
            if (end < 0)
            {
                return null;
            }

            if (index > 0)
            {
                arguments.Add(Encoding.UTF8.GetString(strings[..end]));
            }

            strings = strings[(end + 1)..];
        }

        return arguments;
    }
}
