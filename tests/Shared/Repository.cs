using System.Linq;
using System.Reflection;

namespace ConstGenerics.Tests.Shared;

internal static class Repository
{
    public static readonly string Folder = typeof(Repository).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Repository").Value!;
}
