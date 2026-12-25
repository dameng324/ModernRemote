using ModernRemote.Updates;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private readonly CancellationTokenSource _updateLifetime = new();
    private ReleasePackage? _availableUpdate;
    private DownloadedUpdate? _downloadedUpdate;
    private bool _updateBusy;
    private string _updateStatus = "";

    internal async Task StartAutomaticUpdateCheckAsync()
    {
        if (_preview || !ReleaseUpdater.IsInstalled || _data.DisableAutomaticUpdates)
            return;
        try { await Task.Delay(TimeSpan.FromSeconds(3), _updateLifetime.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        OnUi(() =>
        {
            if (!_closed && !_data.DisableAutomaticUpdates)
                _ = CheckForUpdateAsync();
        });
    }

    private void ToggleAutomaticUpdates()
    {
        Commit(_data with { DisableAutomaticUpdates = !_data.DisableAutomaticUpdates });
    }

    private async Task CheckForUpdateAsync()
    {
        if (_closed || _updateBusy)
            return;
        _updateBusy = true;
        _updateStatus = "正在检查 GitHub Releases…";
        Refresh();
        ReleasePackage? update = null;
        string message;
        try
        {
            if (_preview)
            {
                var version = new Version(0, 1, 0);
                update = new(version, "ModernRemote-0.1.0-win-x64-setup.exe", new Uri("https://example.invalid"), 1, "");
                message = $"可更新到 v{version}。";
            }
            else
            {
                var result = await ReleaseUpdater.Instance.CheckAsync(_updateLifetime.Token).ConfigureAwait(false);
                update = result.Update;
                message = update is not null ? $"可更新到 v{update.Version}。" : result.HasRelease ? "当前已是最新版本。" : "GitHub 暂无正式版本。";
            }
        }
        catch (HttpRequestException) { message = "暂时无法连接 GitHub，请稍后重试。"; }
        catch (OperationCanceledException) { message = "检查更新超时，请重试。"; }
        catch (Exception e) when (e is InvalidDataException or IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        { message = "GitHub 返回的发布信息无法使用。"; }

        OnUi(() =>
        {
            if (_closed)
                return;
            _updateBusy = false;
            if (update != _availableUpdate)
                _downloadedUpdate = null;
            _availableUpdate = update;
            _updateStatus = message;
            Refresh();
        });
    }

    private async Task DownloadUpdateAsync()
    {
        if (_closed || _updateBusy || _availableUpdate is not { } update)
            return;
        _updateBusy = true;
        _updateStatus = "正在下载安装包并校验 SHA-256…";
        Refresh();
        DownloadedUpdate? downloaded = null;
        string message;
        try
        {
            downloaded = _preview ? new("preview.exe", update) : await ReleaseUpdater.Instance.DownloadAsync(update,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernRemote", "updates"),
                _updateLifetime.Token).ConfigureAwait(false);
            message = "安装包已通过校验。安装会关闭当前会话并重启 ModernRemote。";
        }
        catch (InvalidDataException e) { message = e.Message; }
        catch (HttpRequestException) { message = "GitHub 下载失败，请重试。"; }
        catch (OperationCanceledException) { message = "下载超时，请重试。"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { message = "无法写入下载目录。"; }

        OnUi(() =>
        {
            if (_closed)
                return;
            _updateBusy = false;
            _downloadedUpdate = downloaded;
            _updateStatus = message;
            Refresh();
        });
    }

    private void InstallUpdate()
    {
        if (_downloadedUpdate is not { } downloaded || _preview)
            return;
        if (SessionAuthenticationPending)
            throw new InvalidOperationException("请先完成 Windows 的远程桌面验证，再安装更新。");
        if (_putty.Trim() != (_data.PuttyPath ?? ""))
            Commit(_data with { PuttyPath = _putty.Trim() });
        downloaded.StartInstaller(Environment.ProcessId);
        _window.Close();
    }
}
