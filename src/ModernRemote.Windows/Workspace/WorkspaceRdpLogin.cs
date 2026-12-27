using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private sealed class RdpPasswordPrompt(ConnectionTarget target, Guid entryId, OpenSession? replace)
    {
        internal ConnectionTarget Target { get; } = target;
        internal string Account => string.IsNullOrWhiteSpace(Target.User) ? "未配置"
            : string.IsNullOrWhiteSpace(Target.Domain) || Target.User.Contains('\\') || Target.User.Contains('@') ? Target.User
            : $@"{Target.Domain}\{Target.User}";
        internal Guid EntryId { get; } = entryId;
        internal OpenSession? Replace { get; } = replace;
        internal string Password = "";
        internal bool Remember;
    }

    private bool PromptForRdpPassword(ConnectionTarget target, Guid? entryId, OpenSession? replace, out string? password)
    {
        password = null;
        if (target.Protocol != "RDP" || entryId is not { } id)
            return false;
        ValidateRdpEndpoint(target);
        if (target.Credential is { } credential && _credentials.Read(credential) is { Length: > 0 } saved)
        {
            password = saved;
            return false;
        }
        _sessionMenu = null;
        _rdpPrompt = new(target, id, replace);
        _notice = "";
        return true;
    }

    private void SubmitRdpPassword(bool windowsLogin = false)
    {
        if (_rdpPrompt is not { } login)
            return;
        if (!windowsLogin && login.Password.Length == 0)
            throw new ArgumentException("请输入密码，或选择使用 Windows 登录。");
        var password = windowsLogin ? null : login.Password;
        var target = login.Target;
        if (login.Remember && password is not null)
        {
            var entries = _data.Entries.ToList();
            var index = entries.FindIndex(entry => entry.Id == login.EntryId && !entry.Folder);
            if (index < 0)
                throw new InvalidOperationException("保存的连接已删除。");
            var previous = entries[index].Credential;
            var id = Guid.NewGuid();
            _credentials.Save(id, password);
            try
            {
                entries[index] = entries[index] with { Credential = id, RequiresPassword = false, IgnoreInheritedPassword = false };
                Commit(_data with { Entries = entries });
            }
            catch
            {
                TryDeleteUnusedCredential(id);
                throw;
            }
            if (previous is { } old)
                TryDeleteUnusedCredential(old);
            target = ConnectionStore.ResolveDirect(entries[index]);
        }
        if (AttemptConnection(target.Name, () => StartSession(target, login.EntryId, password, login.Replace)))
            CloseDialog();
    }
}
