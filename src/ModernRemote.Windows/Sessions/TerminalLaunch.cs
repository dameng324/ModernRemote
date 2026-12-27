using System.Text;

namespace ModernRemote.Sessions;

internal sealed record TerminalLaunch(string Program, string Arguments, string WorkingDirectory)
{
    internal static TerminalLaunch Parse(string? command, string? directory)
    {
        var (program, arguments) = ParseCommand(command);
        var cwd = string.IsNullOrWhiteSpace(directory) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : directory.Trim();
        if (!Path.IsPathFullyQualified(cwd))
            throw new ArgumentException("请输入起始目录的绝对路径。");
        return new(program, arguments, cwd);
    }

    internal static bool IsSshCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return false;
        try
        {
            var (program, _) = ParseCommand(command);
            var name = Path.GetFileName(program);
            return name.Equals("ssh", StringComparison.OrdinalIgnoreCase) || name.Equals("ssh.exe", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
    }

    private static (string Program, string Arguments) ParseCommand(string? command)
    {
        var text = command?.Trim() ?? "";
        if (text.Length == 0 || text.Length > 30_000 || text.AsSpan().ContainsAny('\0', '\r', '\n'))
            throw new ArgumentException("请输入一行终端启动命令。");

        var quoted = text[0] == '"';
        var start = quoted ? 1 : 0;
        var end = quoted ? text.IndexOf('"', start) : text.AsSpan().IndexOfAny(' ', '\t');
        if (!quoted && end < 0)
            end = text.Length;
        var argsStart = end + (quoted ? 1 : 0);
        if (end <= start || (argsStart < text.Length && text[argsStart] is not (' ' or '\t')))
            throw new ArgumentException("请用双引号包围包含空格的程序路径。");
        var program = text[start..end];
        if (program.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || program.Contains('"')
            || (!Path.IsPathFullyQualified(program) && program.AsSpan().ContainsAny('/', '\\', ':')))
            throw new ArgumentException("请输入程序名称或绝对路径。");

        return (program, text[argsStart..].TrimStart());
    }

    internal string Resolve()
    {
        if (!Directory.Exists(WorkingDirectory))
            throw new DirectoryNotFoundException("终端起始目录不存在或无法访问。");
        if (Path.IsPathFullyQualified(Program))
            return File.Exists(Program) ? Program : throw new FileNotFoundException("找不到终端程序，请检查启动命令中的路径。");

        var name = Path.HasExtension(Program) ? Program : Program + ".exe";
        var systemPath = name.ToLowerInvariant() switch
        {
            "ssh.exe" => Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe"),
            "cmd.exe" => Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            "powershell.exe" => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "pwsh.exe" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe"),
            _ => null,
        };
        if (systemPath is not null && File.Exists(systemPath))
            return systemPath;
        foreach (var part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var folder = part.Trim().Trim('"');
            if (Path.IsPathFullyQualified(folder) && File.Exists(Path.Combine(folder, name)))
                return Path.Combine(folder, name);
        }
        throw new FileNotFoundException(name.Equals("ssh.exe", StringComparison.OrdinalIgnoreCase)
            ? "找不到 ssh.exe。请安装 Windows 的 OpenSSH 客户端，或填写客户端的完整路径。"
            : $"找不到 {name}。请安装该程序，或在启动命令中填写完整路径。");
    }

    internal static string Quote(string value)
    {
        var command = new StringBuilder().Append('"');
        var backslashes = 0;
        foreach (var character in value)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }
            command.Append('\\', character == '"' ? backslashes * 2 + 1 : backslashes).Append(character);
            backslashes = 0;
        }
        return command.Append('\\', backslashes * 2).Append('"').ToString();
    }
}
