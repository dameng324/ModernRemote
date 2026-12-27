using System.Text.Json;
using ModernRemote.Sessions;

namespace ModernRemote.Storage;

internal static class WindowsTerminalImport
{
    internal static string? FindSettings()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] locations =
        [
            @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json",
            @"Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json",
            @"Microsoft\Windows Terminal\settings.json",
        ];
        return locations.Select(location => Path.Combine(local, location)).FirstOrDefault(File.Exists);
    }

    internal static List<ConnectionEntry> Read(string path, Guid parent, ImportDiagnostics diagnostics)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var profiles = Property(document.RootElement, "profiles");
        var list = profiles.ValueKind == JsonValueKind.Array ? profiles : Property(profiles, "list");
        if (list.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("这个文件没有 Windows Terminal 的 profiles.list。请选择 Windows Terminal 的 settings.json。");

        var defaults = Property(profiles, "defaults");
        var entries = new List<ConnectionEntry>();
        foreach (var profile in list.EnumerateArray())
        {
            var name = Text(profile, "name")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                diagnostics.Add("跳过缺少名称的配置");
                continue;
            }
            if (Enabled(profile, defaults, "hidden"))
            {
                diagnostics.Add("跳过隐藏的配置");
                continue;
            }
            if (Enabled(profile, defaults, "elevate"))
            {
                diagnostics.Add($"跳过需要管理员权限的配置「{name}」");
                continue;
            }

            var command = Text(profile, "commandline") ?? Text(defaults, "commandline") ?? BuiltInCommand(profile);
            if (string.IsNullOrWhiteSpace(command))
            {
                diagnostics.Add($"跳过没有明确启动命令的动态配置「{name}」");
                continue;
            }
            command = Environment.ExpandEnvironmentVariables(command).Trim();
            var directory = Property(profile, "startingDirectory").ValueKind == JsonValueKind.Undefined
                ? Text(defaults, "startingDirectory") : Text(profile, "startingDirectory");
            directory = directory is null ? null : Environment.ExpandEnvironmentVariables(directory).Trim();
            try { _ = TerminalLaunch.Parse(command, directory); }
            catch (ArgumentException)
            {
                diagnostics.Add($"跳过启动命令或起始目录不兼容的配置「{name}」");
                continue;
            }

            entries.Add(new(Guid.NewGuid(), parent, false, name)
            {
                Protocol = ConnectionTarget.TerminalProtocol,
                TerminalCommand = command,
                TerminalWorkingDirectory = directory,
                TerminalReview = TerminalMigration.Imported,
            });
        }
        return entries;
    }

    private static string? BuiltInCommand(JsonElement profile)
    {
        var guid = Text(profile, "guid")?.Trim('{', '}').ToLowerInvariant();
        if (guid == "61c54bbd-c2c6-5271-96e7-009a87ff44bf") return "powershell.exe";
        if (guid == "0caa0dad-35be-5f56-a8ff-afceeeaa6101") return "cmd.exe";
        return string.IsNullOrWhiteSpace(Text(profile, "source")) ? "cmd.exe" : null;
    }

    private static bool Enabled(JsonElement profile, JsonElement defaults, string name)
    {
        var value = Property(profile, name).ValueKind;
        return value == JsonValueKind.True || value == JsonValueKind.Undefined && Property(defaults, name).ValueKind == JsonValueKind.True;
    }

    private static string? Text(JsonElement element, string name)
        => Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static JsonElement Property(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
}
