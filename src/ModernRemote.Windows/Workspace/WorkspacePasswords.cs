using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private const string VerificationPending = "等待 Windows Hello 验证…";
    private const string PasswordShown = "密码将在 15 秒后隐藏。";
    private CancellationTokenSource? _passwordVerification;
    private string? _revealed;
    private long _passwordDisplay;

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

    private void ResetPasswordAccess()
    {
        _passwordDisplay++;
        _revealed = null;
        if (_notice is VerificationPending or PasswordShown)
            _notice = "";
        _passwordVerification?.Cancel();
    }

    private async Task RevealAsync(bool copy)
    {
        if (_draft is not { } draft || _passwordVerification is not null)
            return;
        if (ConnectionStore.Resolve(draft.Preview(), _data.Entries).Credential is not { } id)
            return;

        ResetPasswordAccess();
        var request = new CancellationTokenSource();
        _passwordVerification = request;
        _notice = VerificationPending;
        Refresh();
        CredentialVerification result;
        try
        {
            result = await _credentials.VerifyAsync(copy ? "复制远程连接密码" : "查看远程连接密码", request.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { result = CredentialVerification.Canceled; }
        catch (Exception) { result = CredentialVerification.Unavailable; }

        OnUi(() =>
        {
            var canceled = request.IsCancellationRequested;
            _passwordVerification = null;
            request.Dispose();
            if (_closed)
                return;
            Perform(() =>
            {
                if (canceled || _draft != draft || ConnectionStore.Resolve(draft.Preview(), _data.Entries).Credential != id)
                    return;
                if (result != CredentialVerification.Verified)
                {
                    _notice = VerificationMessage(result);
                    return;
                }

                var value = _credentials.Read(id) ?? throw new InvalidOperationException("凭据已不存在，请重新输入密码。");
                if (copy)
                {
                    _credentials.Copy(value);
                    _notice = "密码已复制。";
                    return;
                }
                _revealed = value;
                _notice = PasswordShown;
                _ = HidePasswordAsync(_passwordDisplay);
            });
        });
    }

    private async Task HidePasswordAsync(long display)
    {
        await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
        OnUi(() =>
        {
            if (_closed || _passwordDisplay != display)
                return;
            _revealed = null;
            if (_notice == PasswordShown)
                _notice = "密码已隐藏。";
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
        _ => "当前无法使用 Windows Hello 验证。",
    };
}
