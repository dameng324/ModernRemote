using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private readonly Ref<Element> _treeRenameInput = new();
    private TreeRename? _treeRename;

    private sealed class TreeRename(ConnectionEntry entry)
    {
        internal Guid Id { get; } = entry.Id;
        internal string Name = entry.Name;
    }

    private void StartTreeRename(ConnectionEntry entry)
    {
        _treeMenu = null;
        SelectTreeItem(entry.Id);
        _treeRename = new(entry);
        _notice = "";
        Root?.RequestAfterLayout(() => _treeRenameInput.Current?.Focus(new FocusOptions { SelectText = true }));
    }

    private void OnTreeRenameKey(KeyEvent key)
    {
        if (key.DefaultPrevented || key.IsComposing || _treeRename is not { } rename)
            return;
        if (key.PhysicalKey is not (PhysicalKey.Enter or PhysicalKey.NumpadEnter or PhysicalKey.Escape))
            return;

        key.PreventDefault();
        Perform(() =>
        {
            if (key.PhysicalKey != PhysicalKey.Escape)
            {
                var name = rename.Name.Trim();
                if (name.Length == 0)
                    throw new ArgumentException("请输入名称。");

                var entries = _data.Entries.ToList();
                var index = entries.FindIndex(entry => entry.Id == rename.Id);
                if (index >= 0 && entries[index].Name != name)
                {
                    entries[index] = entries[index] with { Name = name };
                    Commit(_data with { Entries = entries });
                    _notice = "已重命名。";
                }
            }
            _treeRename = null;
            Root?.RequestAfterLayout(() => _connectionTree.Current?.ElementChildren
                .FirstOrDefault(row => row.GetAttribute("data-entry-id") == rename.Id.ToString())?.ElementChildren
                .FirstOrDefault(child => child.HasClass("tree-select"))?.Focus());
        });
    }

    private void CancelTreeRename(TreeRename rename)
    {
        if (_treeRename != rename)
            return;
        _treeRename = null;
        Refresh();
    }

    private void ToggleStartupConnection(Guid id)
    {
        var entries = _data.Entries.ToList();
        var index = entries.FindIndex(entry => entry.Id == id && !entry.Folder);
        if (index < 0)
            return;
        var entry = entries[index];
        entries[index] = entry with { OpenOnStartup = !entry.OpenOnStartup };
        Commit(_data with { Entries = entries });
        _notice = entry.OpenOnStartup ? $"已关闭「{entry.Name}」的启动时自动打开。" : $"已启用「{entry.Name}」的启动时自动打开。";
    }
}
