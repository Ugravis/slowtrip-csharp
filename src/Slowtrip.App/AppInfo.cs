using System.Reflection;
using System.Text;

namespace Slowtrip.App;

/// <summary>Name and version of the game, as shown in the menus. UTF-8, built once.</summary>
public static class AppInfo
{
    private const int CommitLength = 7;

    private static readonly byte[] VersionText = Encoding.UTF8.GetBytes(FormatVersion(
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion));

    public static ReadOnlySpan<byte> Name => "slowtrip"u8;

    /// <summary>"v1.2.0", plus the short commit when the build knows it: "v1.2.0 (c3eaa8c)".</summary>
    public static ReadOnlySpan<byte> Version => VersionText;

    /// <summary>Informational version "1.2.0+&lt;commit&gt;" to "v1.2.0 (&lt;short commit&gt;)".</summary>
    internal static string FormatVersion(string? informational)
    {
        if (string.IsNullOrEmpty(informational))
        {
            return "dev";
        }

        var plus = informational.IndexOf('+');
        if (plus < 0)
        {
            return $"v{informational}";
        }

        var commit = informational[(plus + 1)..];
        return $"v{informational[..plus]} ({commit[..Math.Min(commit.Length, CommitLength)]})";
    }
}
