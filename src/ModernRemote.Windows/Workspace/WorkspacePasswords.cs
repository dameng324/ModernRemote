using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private const string VerificationPending = "等待 Windows Hello 验证…";
    private const string PasswordShown = "密码将在 15 秒后隐藏。";
    private CancellationTokenSource? _passwordVerification;
    private string? _revealed;
    private bool _revealedGateway;
    private string? _passwordNotice;
    private bool _passwordNoticeGateway;
    private long _passwordDisplay;
    private long _credentialVerificationExpiresAt;
    private bool HasRecentCredentialVerification => Environment.TickCount64 < _credentialVerificationExpiresAt;

    private void RememberCredentialVerification(bool fresh)
    {
        if (fresh)
            _credentialVerificationExpiresAt = Environment.TickCount64 + (long)TimeSpan.FromMinutes(30).TotalMilliseconds;
    }

    private void ToggleRememberPassword(ConnectionDraft draft)
    {
        draft.RememberPassword = !draft.RememberPassword;
        if (!draft.RememberPassword)
            draft.Password = "";
        ResetPasswordAccess();
    }

    private void SetPasswordSource(ConnectionDraft draft, PasswordChoice choice)
    {
        draft.Password = "";
        draft.RememberPassword = false;
        draft.PasswordSource = choice;
        ResetPasswordAccess();
    }

    private void ToggleRememberGatewayPassword(ConnectionDraft draft)
    {
        draft.RememberGatewayPassword = !draft.RememberGatewayPassword;
        if (!draft.RememberGatewayPassword)
            draft.GatewayPassword = "";
        ResetPasswordAccess();
    }

    private void SetGatewayPasswordSource(ConnectionDraft draft, PasswordChoice choice)
    {
        draft.GatewayPassword = "";
        draft.RememberGatewayPassword = false;
        draft.GatewayPasswordSource = choice;
        ResetPasswordAccess();
    }

    private void ResetPasswordAccess()
    {
        ConcealPassword();
        _passwordNotice = null;
        _passwordVerification?.Cancel();
    }

    private void ConcealPassword()
    {
        _passwordDisplay++;
        _revealed = null;
        if (_passwordNotice == PasswordShown)
            _passwordNotice = "密码已隐藏。";
    }

    private Guid? EffectivePasswordId(ConnectionDraft draft, bool gateway)
    {
        var target = ConnectionStore.ResolveDirect(draft.Preview());
        if (!gateway)
            return target.Credential;
        return draft.Advanced && target.GatewayAuthentication == RdpGatewayAuthentication.Separate ? target.GatewayCredential : null;
    }

    private async Task RevealAsync(bool copy, bool gateway = false)
    {
        if (_draft is not { } draft || _passwordVerification is not null)
            return;
        if (EffectivePasswordId(draft, gateway) is not { } id)
            return;

        ResetPasswordAccess();
        var request = new CancellationTokenSource();
        _passwordVerification = request;
        _passwordNotice = HasRecentCredentialVerification ? null : VerificationPending;
        _passwordNoticeGateway = gateway;
        Refresh();
        var label = gateway ? "RD Gateway 密码" : "远程连接密码";
        var (result, failure, fresh) = await RequestCredentialVerification((copy ? "复制" : "查看") + label, request.Token).ConfigureAwait(false);

        OnUi(() =>
        {
            var canceled = request.IsCancellationRequested;
            _passwordVerification = null;
            request.Dispose();
            if (_closed)
                return;
            Perform(() =>
            {
                if (canceled || _draft != draft || EffectivePasswordId(draft, gateway) != id)
                    return;
                if (result != CredentialVerification.Verified)
                {
                    _passwordNotice = failure ?? VerificationMessage(result);
                    return;
                }
                if (_window.WindowState == AwAUI.Platform.WindowState.Minimized)
                {
                    _passwordNotice = "请还原窗口，再操作一次。";
                    return;
                }
                RememberCredentialVerification(fresh);
                string? value;
                try { value = _credentials.Read(id); }
                catch (System.ComponentModel.Win32Exception e)
                {
                    _passwordNotice = $"Windows Hello 已通过，读取凭据失败（{e.NativeErrorCode}）。";
                    return;
                }
                if (value is null)
                {
                    _passwordNotice = "凭据已不存在，请重新输入密码。";
                    return;
                }
                if (copy)
                {
                    try { _credentials.Copy(value); }
                    catch (System.ComponentModel.Win32Exception e)
                    {
                        _passwordNotice = $"Windows Hello 已通过，写入剪贴板失败（{e.NativeErrorCode}）。";
                        return;
                    }
                    _passwordNotice = "密码已复制。";
                    return;
                }
                _revealed = value;
                _revealedGateway = gateway;
                _passwordNotice = PasswordShown;
                _ = HidePasswordAsync(_passwordDisplay);
            });
        });
    }

    private async Task<(CredentialVerification Result, string? Error, bool Fresh)> RequestCredentialVerification(string label, CancellationToken cancellation)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (HasRecentCredentialVerification)
                return (CredentialVerification.Verified, null, false);
            var result = await _credentials.VerifyAsync(label, cancellation).ConfigureAwait(false);
            return (result, null, result == CredentialVerification.Verified);
        }
        catch (OperationCanceledException) { return (CredentialVerification.Canceled, null, false); }
        catch (Exception e) { return (CredentialVerification.Unavailable, $"Windows Hello 验证失败（0x{e.HResult:X8}）。", false); }
    }

    private async Task HidePasswordAsync(long display)
    {
        await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
        OnUi(() =>
        {
            if (_closed || _passwordDisplay != display)
                return;
            ConcealPassword();
            Refresh();
        });
    }

    private static string VerificationMessage(CredentialVerification result) => result switch
    {
        CredentialVerification.Canceled => "已取消 Windows Hello 验证。",
        CredentialVerification.Busy => "Windows Hello 正忙，请稍后再试。",
        CredentialVerification.NotConfigured => "请在 Windows 登录选项中设置 Windows Hello。",
        CredentialVerification.DisabledByPolicy => "系统策略禁止使用 Windows Hello 验证。",
        CredentialVerification.RetriesExhausted => "Windows Hello 验证次数已用完。",
        CredentialVerification.DeviceNotPresent => "Windows Hello 报告当前没有可用的验证设备。",
        _ => "当前无法使用 Windows Hello 验证。",
    };
}
