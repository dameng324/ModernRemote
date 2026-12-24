using ModernRemote.Storage;

var directory = Directory.CreateTempSubdirectory("modernremote-store-");
try
{
    var store = new ConnectionStore(directory.FullName);
    var folder = new ConnectionEntry(Guid.NewGuid(), null, true, "Operations")
    {
        Protocol = "SSH", User = "ops", Gateway = "gateway.example.test", Credential = Guid.NewGuid(),
    };
    var child = new ConnectionEntry(Guid.NewGuid(), folder.Id, false, "Host") { Host = "remote.example.test" };
    var initial = new WorkspaceData([folder, child]);
    Require(store.Load(out var recovered).Entries.Count == 0 && !recovered, "first run");
    var inherited = ConnectionStore.Resolve(child, initial.Entries);
    Require(inherited.User == "ops" && inherited.Port == 22 && inherited.Credential == folder.Credential, "folder inheritance");

    var explicitBlank = child with { User = "", Gateway = "", IgnoreInheritedPassword = true };
    var target = ConnectionStore.Resolve(explicitBlank, [folder, explicitBlank]);
    Require(target.User == "" && target.Gateway == "" && !target.Credential.HasValue, "explicit blank overrides inheritance");
    store.Save(initial);
    store.Save(new([folder, explicitBlank]));
    var saved = store.Load(out recovered);
    Require(!recovered && saved.Entries[1] == explicitBlank, "round trip with explicit overrides");
    var moved = explicitBlank with { Parent = null };
    store.Save(new([folder, moved]));
    Require(store.Load(out _).Entries[1] == moved, "move keeps ID and overrides");

    var primary = Path.Combine(directory.FullName, "connections.json");
    var backup = primary + ".bak";
    Require(ConnectionStore.Read(backup).Entries[1] == explicitBlank, "last good backup");
    File.WriteAllText(primary, "broken fixture");
    var recoveryStore = new ConnectionStore(directory.FullName);
    var restored = recoveryStore.Load(out recovered);
    Require(recovered && restored.Entries[1] == explicitBlank, "automatic recovery from a damaged primary");
    recoveryStore.Save(restored with { Dark = false });
    Require(!recoveryStore.Load(out recovered).Dark && !recovered, "save after recovery");
    Require(ConnectionStore.Read(backup).Entries[1] == explicitBlank, "recovery keeps the good backup");
    Require(File.ReadAllText(Directory.GetFiles(directory.FullName, "connections.json.invalid.*").Single()) == "broken fixture", "damaged original preserved");

    Reject(() => recoveryStore.Save(new([folder with { Parent = folder.Id }, explicitBlank])));
    Reject(() => recoveryStore.Save(new([folder, folder])));
    Reject(() => recoveryStore.Save(new([explicitBlank])));
    Require(recoveryStore.Load(out _).Entries[1] == explicitBlank, "invalid writes leave the valid file intact");

    var xml = Path.Combine(directory.FullName, "sample.xml");
    File.WriteAllText(xml, $"""
        <Connections ConfVersion="2.6" xmlns="http://mremoteng.org">
          <Node Type="Container" Name="Imported" Id="{folder.Id}" Protocol="SSH2" Username="deploy" Password="protected-fixture">
            <Node Type="Connection" Name="Inherited" Id="{child.Id}" Hostname="first.example.test" InheritProtocol="True" InheritUsername="True" InheritPassword="True" />
            <Node Type="Connection" Name="Blank" Hostname="second.example.test" Username="" Password="" InheritProtocol="True" />
          </Node>
        </Connections>
        """);
    var imported = ConnectionImport.Read(xml, [folder.Id, child.Id]);
    Require(imported[0].Id != folder.Id && imported[1].Id != child.Id && imported[1].Parent == imported[0].Id, "XML collision remapping");
    var protectedTarget = ConnectionStore.Resolve(imported[1], imported);
    Require(protectedTarget.RequiresPassword && protectedTarget.User == "deploy" && protectedTarget.Port == 22, "XML inherits marked password and supported fields");
    var blankTarget = ConnectionStore.Resolve(imported[2], imported);
    Require(!blankTarget.RequiresPassword && blankTarget.User == "", "XML explicit blanks do not inherit");

    var csv = Path.Combine(directory.FullName, "sample.csv");
    File.WriteAllText(csv, "Name;Id;Parent;NodeType;Hostname;Protocol;Password;InheritPassword\n"
        + "Folder;1;;Container;;SSH2;synthetic-password;False\n"
        + "Child;2;1;Connection;one.example.test;SSH2;;True\n"
        + "Blank;3;1;Connection;two.example.test;SSH2;;False\n");
    var csvRows = ConnectionCsv.Read(csv, []);
    Require(csvRows[0].Password == "synthetic-password" && csvRows[1].Entry.Parent == csvRows[0].Entry.Id, "CSV hierarchy and password columns");
    Require(!csvRows[1].Entry.IgnoreInheritedPassword && csvRows[2].Entry.IgnoreInheritedPassword, "CSV empty and inherited passwords remain distinct");
    Console.WriteLine("PASS saved IDs, directory moves, inheritance, XML and CSV, and backup recovery");

    if (args is [var upstreamFixture])
    {
        var upstream = ConnectionImport.Read(upstreamFixture, []);
        Require(upstream.Count == 18 && upstream.Count(entry => entry.Folder) == 6, "upstream v2.6 hierarchy");
        var upstreamSsh = upstream.Single(entry => entry.Name == "Connection1.3");
        Require(upstreamSsh.Protocol == "SSH" && upstream.FolderPath(upstreamSsh.Parent) == "Folder1", "upstream SSH2 mapping");
        var upstreamChild = upstream.Single(entry => entry.Name == "InheritUsernameConnection");
        Require(upstreamChild.User is null && ConnectionStore.Resolve(upstreamChild, upstream).User == "userFolder2", "upstream username inheritance");
        var upstreamExport = Path.Combine(directory.FullName, "upstream.json");
        ConnectionStore.Write(upstreamExport, new(upstream));
        Require(upstream.SequenceEqual(ConnectionStore.Read(upstreamExport).Entries), "upstream import round trip");
        Console.WriteLine("PASS upstream v2.6 fixture with 18 entries, including six folders");
    }
}
finally { directory.Delete(recursive: true); }

static void Require(bool outcome, string feature)
{
    if (!outcome)
        throw new InvalidOperationException(feature);
}

static void Reject(Action action)
{
    try { action(); }
    catch (InvalidDataException) { return; }
    throw new InvalidOperationException("Invalid hierarchy was accepted.");
}
