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
    Require(inherited.GatewayMode == RdpGatewayMode.Always, "legacy nonempty gateway keeps its original behavior");

    var explicitBlank = child with { User = "", Gateway = "", IgnoreInheritedPassword = true };
    var target = ConnectionStore.Resolve(explicitBlank, [folder, explicitBlank]);
    Require(target.User == "" && target.Gateway == "" && !target.Credential.HasValue, "explicit blank overrides inheritance");
    Require(target.GatewayMode == RdpGatewayMode.Never, "legacy blank gateway disables an inherited gateway");
    store.Save(initial);
    store.Save(new([folder, explicitBlank]));
    var saved = store.Load(out recovered);
    Require(!recovered && saved.Entries[1] == explicitBlank, "round trip with explicit overrides");
    var otherInstance = new ConnectionStore(directory.FullName);
    var stale = otherInstance.Load(out _);
    Require(stale.Entries[1].Parent == folder.Id, "second instance starts with the previous folder hierarchy");
    var moved = explicitBlank with { Parent = null };
    store.Save(new([folder, moved]), saved);
    Require(store.Load(out _).Entries[1] == moved, "move keeps ID and overrides");

    var primary = Path.Combine(directory.FullName, "connections.json");
    var backup = primary + ".bak";
    Require(ConnectionStore.Read(backup).Entries[1] == explicitBlank, "last good backup");
    var backupBeforeCollapse = File.ReadAllBytes(backup);
    var beforeConflict = File.ReadAllBytes(primary);
    try
    {
        otherInstance.Save(stale with { Dark = false }, stale);
        throw new InvalidOperationException("A stale theme change replaced the newer connections.");
    }
    catch (InvalidOperationException error) when (error.Message.StartsWith("连接文件已被", StringComparison.Ordinal)) { }
    Require(File.ReadAllBytes(primary).SequenceEqual(beforeConflict) && File.ReadAllBytes(backup).SequenceEqual(backupBeforeCollapse),
        "rejecting a stale save preserves the primary and backup byte for byte");
    var protectedPaths = new List<string> { primary, backup, Path.Combine(directory.FullName, ".", "connections.json") };
    if (OperatingSystem.IsWindows())
    {
        protectedPaths.Add(Path.Combine(directory.FullName, "CONNECTIONS.JSON"));
        protectedPaths.Add(@"\\?\" + primary);
    }
    foreach (var path in protectedPaths)
    {
        try
        {
            otherInstance.Export(path, stale);
            throw new InvalidOperationException("Export replaced a protected workspace file.");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("导出文件不能覆盖", StringComparison.Ordinal)) { }
    }
    Require(File.ReadAllBytes(primary).SequenceEqual(beforeConflict) && File.ReadAllBytes(backup).SequenceEqual(backupBeforeCollapse),
        "rejecting export destinations leaves both workspace files byte for byte intact");
    var export = Path.Combine(directory.FullName, "export.json");
    otherInstance.Export(export, stale);
    Require(ConnectionStore.Read(export).Entries.SequenceEqual(stale.Entries), "export can write the visible connections to a separate file");

    var modernDirectory = Path.Combine(directory.FullName, "modern");
    var inheritedGateway = Guid.NewGuid();
    var legacyFolder = folder with { GatewayCredential = inheritedGateway, Description = "Folder notes", RedirectPrinters = true };
    var legacyData = new WorkspaceData([legacyFolder, child, explicitBlank with { Id = Guid.NewGuid() }]);
    new ConnectionStore(modernDirectory).Save(legacyData);
    var upgradedStore = new ConnectionStore(modernDirectory, independent: true);
    var upgraded = upgradedStore.Load(out _);
    Require(upgraded.IndependentConnections && upgraded.Entries[1].Description == "Folder notes", "legacy notes are copied to the originally inheriting connection");
    foreach (var row in legacyData.Entries.Where(entry => !entry.Folder))
        Require(ConnectionStore.Resolve(row, legacyData.Entries) == ConnectionStore.ResolveDirect(upgraded.Entries.Single(entry => entry.Id == row.Id)),
            "materializing settings preserves the resolved connection including credential references and explicit blanks");
    var regrouped = upgraded.Entries[1] with { Parent = null };
    Require(ConnectionStore.ResolveDirect(regrouped) == ConnectionStore.ResolveDirect(upgraded.Entries[1]), "moving an upgraded connection keeps its settings");
    var changed = upgraded.Entries.ToList();
    changed[0] = changed[0] with { Description = "Edited folder notes", User = "somebody else" };
    upgradedStore.Save(upgraded with { Entries = changed }, upgraded);
    Require(upgradedStore.Load(out _).Entries[1].User == "ops" && !ConnectionStore.Read(Path.Combine(modernDirectory, "connections.json.bak")).IndependentConnections,
        "folder changes leave upgraded connections independent and the original file is backed up");

    var credentialsFile = Path.Combine(directory.FullName, "synthetic-password-backup.json");
    var readCount = 0;
    upgradedStore.ExportWithPasswords(credentialsFile, upgraded, id =>
    {
        readCount++;
        return id == inheritedGateway ? "synthetic gateway" : "synthetic connection";
    });
    Require(readCount == 2, "shared credential references are read only once per export");
    var restoredPasswords = ConnectionImport.ReadModernWithPasswords(credentialsFile, upgraded.Entries.Select(row => row.Id), out var independent);
    Require(independent && restoredPasswords[1].Entry.Parent == restoredPasswords[0].Entry.Id && restoredPasswords[1].Entry.Id != child.Id
        && restoredPasswords[1] is { Password: "synthetic connection", GatewayPassword: "synthetic gateway" }, "plaintext backups restore positions and saved passwords with new local references");
    var beforeRejectedExport = File.ReadAllBytes(credentialsFile);
    try
    {
        upgradedStore.ExportWithPasswords(credentialsFile, upgraded, _ => null);
        throw new InvalidOperationException("A credential export without the required secret unexpectedly succeeded.");
    }
    catch (InvalidOperationException e) when (e.Message.Contains("有已保存的凭据无法读取", StringComparison.Ordinal)) { }
    Require(File.ReadAllBytes(credentialsFile).SequenceEqual(beforeRejectedExport), "a missing credential causes no partial overwrite");
    var updated = otherInstance.SetFolderCollapsed(folder.Id, true);
    Require(updated.Entries[0].Collapsed && updated.Entries[1] == moved,
        "a folder toggle returns the persisted entries, including another instance's edits");
    var afterRestart = new ConnectionStore(directory.FullName).Load(out recovered);
    Require(!recovered && afterRestart.Entries[0].Collapsed && afterRestart.Entries[1] == moved,
        "folder collapse survives reopening without overwriting a move from another instance");
    Require(File.ReadAllBytes(backup).SequenceEqual(backupBeforeCollapse), "folder collapse leaves the last connection backup intact");
    otherInstance.Save(updated with { Dark = false }, updated);
    var afterRetry = store.Load(out _);
    Require(!afterRetry.Dark && afterRetry.Entries.SequenceEqual(updated.Entries), "saving a fresh snapshot preserves the moved connection");
    File.WriteAllText(primary, "broken fixture");
    var recoveryStore = new ConnectionStore(directory.FullName);
    var restored = recoveryStore.Load(out recovered);
    Require(recovered && restored.Entries[1] == moved, "automatic recovery from a damaged primary");
    recoveryStore.SetFolderCollapsed(folder.Id, false);
    Require(!recoveryStore.Load(out recovered).Entries[0].Collapsed && !recovered, "changing folder state after recovery repairs the primary");
    Require(ConnectionStore.Read(backup).Entries[1] == moved, "recovery keeps the good backup");
    Require(File.ReadAllText(Directory.GetFiles(directory.FullName, "connections.json.invalid.*").Single()) == "broken fixture", "damaged original preserved");

    Reject(() => recoveryStore.Save(new([folder with { Parent = folder.Id }, explicitBlank])));
    Reject(() => recoveryStore.Save(new([folder, folder])));
    Reject(() => recoveryStore.Save(new([explicitBlank])));
    Require(recoveryStore.Load(out _).Entries[1] == moved, "invalid writes leave the valid file intact");

    var xml = Path.Combine(directory.FullName, "sample.xml");
    File.WriteAllText(xml, $"""
        <Connections ConfVersion="2.6" xmlns="http://mremoteng.org">
          <Node Type="Container" Name="Imported" Id="{folder.Id}" Protocol="SSH2" Username="deploy" Password="protected-fixture" PuttySession="Ops &amp; QA" Expanded="False"
                Descr="Deploy &amp; verify&#10;后续检查" UserField="OPS-101">
            <Node Type="Connection" Name="Inherited" Id="{child.Id}" Hostname="first.example.test" InheritProtocol="True" InheritUsername="True" InheritPassword="True" InheritPuttySession="True" Expanded="False"
                  Descr="Stale description" InheritDescription="True" UserField="stale-value" InheritUserField="True" />
            <Node Type="Connection" Name="Blank" Hostname="second.example.test" Username="" Password="" InheritProtocol="True" PuttySession="Default Settings" Descr="" UserField="" />
          </Node>
        </Connections>
        """);
    var imported = ConnectionImport.Read(xml, [folder.Id, child.Id]);
    Require(imported[0].Id != folder.Id && imported[1].Id != child.Id && imported[1].Parent == imported[0].Id, "XML collision remapping");
    Require(imported[0].Collapsed && !imported[1].Collapsed, "XML Expanded applies to folders only");
    var folderStateExport = Path.Combine(directory.FullName, "folder-state.json");
    ConnectionStore.Write(folderStateExport, new(imported));
    var restoredFolderState = ConnectionImport.ReadModern(folderStateExport, imported.Select(entry => entry.Id));
    Require(restoredFolderState[0].Collapsed && restoredFolderState[0].Id != imported[0].Id
        && restoredFolderState[1].Parent == restoredFolderState[0].Id, "JSON export and import keep collapse state with remapped IDs");
    Require(restoredFolderState[0] is { Description: "Deploy & verify\n后续检查", UserField: "OPS-101" }
        && restoredFolderState[1] is { Description: null, UserField: null }
        && restoredFolderState[2] is { Description: "", UserField: "" }, "XML Descr and UserField preserve content, inheritance, and blanks through JSON");
    var protectedTarget = ConnectionStore.Resolve(imported[1], imported);
    Require(protectedTarget.RequiresPassword && protectedTarget.User == "deploy" && protectedTarget.Port == 22, "XML inherits marked password and supported fields");
    var blankTarget = ConnectionStore.Resolve(imported[2], imported);
    Require(!blankTarget.RequiresPassword && blankTarget.User == "", "XML explicit blanks do not inherit");
    Require(protectedTarget.PuttySession == "Ops & QA" && blankTarget.PuttySession == "", "XML named PuTTY inheritance and default override");

    var csv = Path.Combine(directory.FullName, "sample.csv");
    File.WriteAllText(csv, "Name;Id;Parent;NodeType;Hostname;Protocol;Password;InheritPassword;PuttySession;InheritPuttySession;Description;InheritDescription;UserField;InheritUserField\n"
        + "Folder;1;;Container;;SSH2;synthetic-password;False;Ops & QA;False;\"Deploy; verify\n后续检查\";False;OPS-101;False\n"
        + "Child;2;1;Connection;one.example.test;SSH2;;True;;True;stale;True;stale;True\n"
        + "Blank;3;1;Connection;two.example.test;SSH2;;False;Default Settings;False;;False;;False\n");
    var csvRows = ConnectionCsv.Read(csv, []);
    Require(csvRows[0].Password == "synthetic-password" && csvRows[1].Entry.Parent == csvRows[0].Entry.Id, "CSV hierarchy and password columns");
    Require(!csvRows[0].Entry.Collapsed, "CSV without an expansion field defaults to expanded");
    Require(!csvRows[1].Entry.IgnoreInheritedPassword && csvRows[2].Entry.IgnoreInheritedPassword, "CSV empty and inherited passwords remain distinct");
    var csvEntries = csvRows.Select(row => row.Entry).ToList();
    recoveryStore.Save(new(csvEntries));
    var reloaded = recoveryStore.Load(out _).Entries;
    Require(ConnectionStore.Resolve(reloaded[1], reloaded).PuttySession == "Ops & QA" &&
        ConnectionStore.Resolve(reloaded[2], reloaded).PuttySession == "", "CSV PuTTY inheritance and default override survive JSON round trip");
    Require(reloaded[0] is { Description: "Deploy; verify\n后续检查", UserField: "OPS-101" }
        && reloaded[1] is { Description: null, UserField: null } && reloaded[2] is { Description: "", UserField: "" },
        "CSV preserves multiline descriptions, user fields and the difference between inheritance and blank values");
    var upstreamCsv = Path.Combine(directory.FullName, "mremoteng-inheritance.csv");
    File.WriteAllText(upstreamCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;Port;InheritProtocol;InheritSoundQuality\n"
        + "Server;2;1;Connection;one.example.test;RDP;22;True;False;\n"
        + "Folder;1;root;Container;;SSH2;;False;False;\n");
    var upstreamCsvRows = ConnectionCsv.Read(upstreamCsv, []);
    var upstreamCsvEntries = upstreamCsvRows.Select(row => row.Entry).ToList();
    Require(upstreamCsvEntries[0].Parent == upstreamCsvEntries[1].Id && upstreamCsvEntries[1].Parent is null
        && ConnectionStore.Resolve(upstreamCsvEntries[0], upstreamCsvEntries).Protocol == "SSH",
        "CSV inheritance export accepts a terminal delimiter and child-first order");
    Console.WriteLine("PASS guarded saves, directory moves, inheritance, XML and CSV, and backup recovery");

    var selectedDrives = folder with { RedirectDriveLetters = "e:、 d:; E" };
    var allDrives = child with { Id = Guid.NewGuid(), RedirectDrives = true };
    var noDrives = child with { Id = Guid.NewGuid(), RedirectDrives = false };
    recoveryStore.Save(new([selectedDrives, child, allDrives, noDrives]));
    var driveEntries = recoveryStore.Load(out _).Entries;
    Require(ConnectionStore.Resolve(driveEntries[1], driveEntries) is { RedirectDrives: false, RedirectDriveLetters: "D,E" }
        && ConnectionStore.Resolve(driveEntries[2], driveEntries) is { RedirectDrives: true, RedirectDriveLetters: null }
        && ConnectionStore.Resolve(driveEntries[3], driveEntries) is { RedirectDrives: false, RedirectDriveLetters: null },
        "all, off and selective drive modes override each other across directory inheritance");
    Reject(() => recoveryStore.Save(new([folder with { RedirectDriveLetters = "*" }])));
    Reject(() => recoveryStore.Save(new([folder with { RedirectDrives = true, RedirectDriveLetters = "D" }])));
    Console.WriteLine("PASS selective RDP drive settings, inheritance and validation");

    var terminalCsv = Path.Combine(directory.FullName, "terminals.csv");
    File.WriteAllText(terminalCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;Port;PuttySession;InheritPuttySession\n"
        + "Devices;1;;Container;;RDP;;Lab terminal;False\n"
        + "Telnet;2;1;Connection;localhost;Telnet;;;True\n"
        + "Rlogin;3;1;Connection;localhost;Rlogin;;;True\n"
        + "Raw;4;1;Connection;localhost;RAW;2233;;True\n"
        + "VNC;5;1;Connection;localhost;VNC;;;False\n");
    recoveryStore.Save(new(ConnectionCsv.Read(terminalCsv, []).Select(row => row.Entry).ToList()));
    var terminals = recoveryStore.Load(out _).Entries;
    Require(ConnectionStore.Resolve(terminals[1], terminals) is { Protocol: "TELNET", Port: 23, PuttySession: "Lab terminal" }
        && ConnectionStore.Resolve(terminals[2], terminals) is { Protocol: "RLOGIN", Port: 513, PuttySession: "Lab terminal" }
        && ConnectionStore.Resolve(terminals[3], terminals) is { Protocol: "RAW", Port: 2233, PuttySession: "Lab terminal" }
        && ConnectionTarget.DefaultPort("RAW") == 23 && !ConnectionTarget.Supports("VNC"),
        "imported PuTTY endpoints retain inheritance, custom ports, and mRemoteNG protocol defaults");

    var duplicateDirectory = Path.Combine(directory.FullName, "duplicates");
    var duplicateStore = new ConnectionStore(duplicateDirectory);
    var nested = new ConnectionEntry(Guid.NewGuid(), folder.Id, true, "Nested") { Collapsed = true };
    var leaf = child with { Parent = nested.Id, User = "", GatewayCredential = Guid.NewGuid() };
    var reserved = folder with { Id = Guid.NewGuid(), Name = "Operations（副本）", Credential = null };
    duplicateStore.Save(new([leaf, nested, folder, reserved]));
    var otherDuplicateStore = new ConnectionStore(duplicateDirectory);
    Require(otherDuplicateStore.Load(out _).Entries.Count == 4, "second instance loads the tree before duplication");
    var (copiedData, copiedFolder) = duplicateStore.Duplicate(folder.Id);
    var copiedNested = copiedData.Entries.Single(entry => entry.Parent == copiedFolder.Id);
    var copiedLeaf = copiedData.Entries.Single(entry => entry.Parent == copiedNested.Id);
    Require(copiedFolder.Name == "Operations（副本 2）" && copiedFolder.Id != folder.Id
        && copiedFolder.Parent == folder.Parent && copiedFolder.Credential == folder.Credential,
        "folder duplicate is adjacent and selects an unused name with the original credential reference");
    Require(copiedData.Entries.IndexOf(copiedFolder) == copiedData.Entries.IndexOf(folder) + 1, "duplicate is placed below its source");
    Require(copiedNested.Id != nested.Id && copiedLeaf.Id != leaf.Id
        && (copiedNested with { Id = nested.Id, Parent = folder.Id }) == nested
        && (copiedLeaf with { Id = leaf.Id, Parent = nested.Id }) == leaf,
        "child-first input copies the entire subtree with new IDs, settings, and overrides");
    var (updatedDuplicates, nextCopy) = otherDuplicateStore.Duplicate(folder.Id);
    Require(nextCopy.Name == "Operations（副本 3）" && updatedDuplicates.Entries.Contains(copiedFolder),
        "another instance duplicates from the persisted tree and keeps the previous copy");
    var (singleCopyData, singleCopy) = duplicateStore.Duplicate(leaf.Id);
    Require(singleCopy.Parent == nested.Id && singleCopy.Id != leaf.Id && singleCopy.GatewayCredential == leaf.GatewayCredential
        && singleCopyData.Entries.Count == 11 && duplicateStore.Load(out _).Entries.SequenceEqual(singleCopyData.Entries),
        "single connection duplication and JSON readback");
    Console.WriteLine("PASS connection and directory duplicates preserve inheritance, names, and credential references");

    var gatewayXml = Path.Combine(directory.FullName, "gateway.xml");
    File.WriteAllText(gatewayXml, """
        <Connections>
          <Node Type="Container" Name="Gateway folder" Protocol="RDP" RDGatewayHostname="gateway.example.test"
                RDGatewayUsageMethod="Detect" RedirectPorts="True" RedirectPrinters="True" RedirectSmartCards="True" RedirectKeys="True"
                RDGatewayUseConnectionCredentials="No" RDGatewayUsername="relay" RDGatewayDomain="EDGE" RDGatewayPassword="protected-fixture">
            <Node Type="Connection" Name="Inherited Gateway" InheritRDGatewayUsageMethod="True"
                  InheritRDGatewayHostname="True" InheritRedirectPorts="True" InheritRedirectSmartCards="True"
                  RedirectPrinters="False" InheritRedirectKeys="True" RedirectKeys="False" InheritRDGatewayUseConnectionCredentials="True"
                  InheritRDGatewayUsername="True" InheritRDGatewayDomain="True" InheritRDGatewayPassword="True" />
            <Node Type="Connection" Name="No Gateway" InheritRDGatewayHostname="True" RDGatewayUsageMethod="Never" RedirectKeys="False"
                  RDGatewayUseConnectionCredentials="SmartCard" RDGatewayPassword="" />
          </Node>
        </Connections>
        """);
    var gatewayEntries = ConnectionImport.Read(gatewayXml, []);
    var detect = ConnectionStore.Resolve(gatewayEntries[1], gatewayEntries);
    Require(detect.Gateway == "gateway.example.test" && detect.GatewayMode == RdpGatewayMode.Detect, "XML inherits detect mode and gateway host");
    Require(detect.RedirectPorts && detect.RedirectSmartCards && !detect.RedirectPrinters, "XML device overrides and inheritance");
    var direct = ConnectionStore.Resolve(gatewayEntries[2], gatewayEntries);
    Require(direct.Gateway == detect.Gateway && direct.GatewayMode == RdpGatewayMode.Never, "explicit direct mode retains the hostname");
    Require(detect.RedirectKeys && !direct.RedirectKeys, "XML keyboard inheritance and explicit override");
    Require(detect.GatewayAuthentication == RdpGatewayAuthentication.Separate && detect.GatewayUser == "relay"
        && detect.GatewayDomain == "EDGE" && detect.GatewayRequiresPassword && detect.GatewayCredential is null,
        "XML independent gateway account inheritance and protected password marker");
    Require(direct.GatewayAuthentication == RdpGatewayAuthentication.SmartCard && !direct.GatewayRequiresPassword,
        "XML smart card and explicit gateway password override");
    var inheritedBlank = gatewayEntries[1] with { Gateway = "" };
    Require(ConnectionStore.Resolve(inheritedBlank, gatewayEntries).GatewayMode == RdpGatewayMode.Never,
        "legacy blank overrides a configured parent gateway mode");
    recoveryStore.Save(new(gatewayEntries));
    Require(recoveryStore.Load(out _).Entries.SequenceEqual(gatewayEntries), "gateway modes and redirection settings survive JSON round trip");

    var gatewayCsv = Path.Combine(directory.FullName, "gateway.csv");
    File.WriteAllText(gatewayCsv,
        "Name;Id;Parent;NodeType;Hostname;Protocol;RDGatewayHostname;RDGatewayUsageMethod;RedirectPorts;RedirectPrinters;RedirectSmartCards;RedirectKeys;InheritRedirectKeys;InheritRDGatewayHostname\n"
        + "Gateway;rdp;;Container;;RDP;gateway.example.test;Always;False;True;True;True;False;False\n"
        + "Desktop;child;rdp;Connection;desktop.example.test;RDP;;;;;;False;True;True\n");
    var gatewayCsvRows = ConnectionCsv.Read(gatewayCsv, []);
    var always = ConnectionStore.Resolve(gatewayCsvRows[1].Entry, gatewayCsvRows.Select(row => row.Entry).ToList());
    Require(always.Gateway == detect.Gateway && always.GatewayMode == RdpGatewayMode.Always
        && !always.RedirectPorts && always.RedirectPrinters && always.RedirectSmartCards, "CSV gateway and device settings");
    Require(gatewayCsvRows[1].Entry.RedirectKeys is null && always.RedirectKeys, "CSV keyboard inheritance");
    Require(!ConnectionStore.Resolve(new(Guid.NewGuid(), null, false, "Legacy"), []).RedirectKeys, "missing keyboard option retains default");
    Console.WriteLine("PASS RDP gateway mode and device and keyboard options across XML, CSV and JSON");

    var displayXml = Path.Combine(directory.FullName, "display.xml");
    File.WriteAllText(displayXml, """
        <Connections>
          <Node Type="Container" Name="Desktop displays" ConnectToConsole="True" Resolution="Res1440x900" AutomaticResize="False"
                Colors="Colors24Bit" CacheBitmaps="True" DisplayWallpaper="False" DisplayThemes="False" EnableFontSmoothing="True" EnableDesktopComposition="True">
            <Node Type="Connection" Name="Inherited" InheritUseConsoleSession="True" ConnectToConsole="False"
                  InheritResolution="True" Resolution="FitToWindow" InheritAutomaticResize="True" AutomaticResize="True"
                  Colors="Colors32Bit" InheritColors="True" CacheBitmaps="False" InheritCacheBitmaps="True"/>
            <Node Type="Connection" Name="Override" ConnectToConsole="False" Resolution="SmartSize" AutomaticResize="True"
                  Colors="Colors256" CacheBitmaps="False" DisplayWallpaper="True" DisplayThemes="True" EnableFontSmoothing="False" EnableDesktopComposition="False"/>
            <Node Type="Connection" Name="Fullscreen" Resolution="Fullscreen"/>
            <Node Type="Connection" Name="Unrecognized resolution" Resolution="Res12x0"/>
          </Node>
        </Connections>
        """);
    var displayDiagnostics = new ImportDiagnostics();
    var displayEntries = ConnectionImport.Read(displayXml, [], displayDiagnostics);
    var fixedTarget = ConnectionStore.Resolve(displayEntries[1], displayEntries);
    Require(fixedTarget.RdpDisplay == new RdpDisplay(RdpDisplayMode.Fixed, 1440, 900) &&
        fixedTarget.RdpAdminSession && !fixedTarget.RdpAutomaticResize, "XML aliases and display inheritance");
    Require(fixedTarget.RdpPerformance == new RdpPerformance(24, true, false, false, true, true), "XML display performance migration and inheritance");
    var scaledTarget = ConnectionStore.Resolve(displayEntries[2], displayEntries);
    Require(scaledTarget.RdpDisplay.Mode == RdpDisplayMode.SmartSize && !scaledTarget.RdpDisplay.FitsWindow &&
        !scaledTarget.RdpAdminSession && scaledTarget.RdpAutomaticResize, "XML explicit admin and display overrides");
    Require(scaledTarget.RdpPerformance == new RdpPerformance(8, false, true, true, false, false), "XML display performance overrides");
    Require(ConnectionStore.Resolve(displayEntries[3], displayEntries).RdpDisplay.Mode == RdpDisplayMode.Fullscreen, "XML fullscreen");
    Require(displayDiagnostics.Messages.Single().Contains("桌面尺寸无法识别") &&
        ConnectionStore.Resolve(displayEntries[4], displayEntries).RdpDisplay == fixedTarget.RdpDisplay, "invalid XML size reports inherited fallback");
    var displayCsv = Path.Combine(directory.FullName, "display.csv");
    File.WriteAllText(displayCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;UseConsoleSession;InheritUseConsoleSession;Resolution;InheritResolution;AutomaticResize;InheritAutomaticResize;Colors;InheritColors;DisplayWallpaper;InheritDisplayWallpaper;EnableFontSmoothing;CacheBitmaps;DisplayThemes;EnableDesktopComposition\n"
        + "Folder;1;;Container;;RDP;True;False;Res3840x2160;False;False;False;32;False;False;False;True;True;False;True\n"
        + "Desktop;2;1;Connection;localhost;RDP;False;True;FitToWindow;True;True;True;Colors16Bit;True;True;True;False;False;True;False\n"
        + "Invalid;3;1;Connection;localhost;RDP;;;;;;;12;False;Unknown;False;;;;\n");
    var csvDisplayDiagnostics = new ImportDiagnostics();
    var importedDisplays = ConnectionCsv.Read(displayCsv, [], csvDisplayDiagnostics).Select(row => row.Entry).ToList();
    recoveryStore.Save(new(importedDisplays));
    var savedDisplays = recoveryStore.Load(out _).Entries;
    var csvDisplay = ConnectionStore.Resolve(savedDisplays[1], savedDisplays);
    Require(csvDisplay.RdpDisplay == new RdpDisplay(RdpDisplayMode.Fixed, 3840, 2160) &&
        csvDisplay.RdpAdminSession && !csvDisplay.RdpAutomaticResize, "CSV named settings survive round trip");
    Require(csvDisplay.RdpPerformance == new RdpPerformance(32, false, false, true, false, false), "CSV graphics settings survive JSON round trip");
    Require(csvDisplayDiagnostics.Messages.Any(message => message.Contains("颜色深度无法识别"))
        && csvDisplayDiagnostics.Messages.Any(message => message.Contains("桌面壁纸设置无法识别"))
        && savedDisplays[2].RdpPerformance == default, "invalid CSV graphics options report inherited fallback");
    Require(ConnectionStore.Resolve(child, [child]).RdpDisplay.FitsWindow &&
        ConnectionStore.Resolve(child, [child]).RdpAutomaticResize, "legacy JSON without display fields keeps dynamic sizing");
    Require(ConnectionStore.Resolve(child, [child]).RdpPerformance == default, "legacy ModernRemote profiles keep the control graphics defaults");
    Reject(() => recoveryStore.Save(new([child with { Parent = null, RdpDisplay = new(RdpDisplayMode.Fixed, -1, 0) }])));
    Reject(() => recoveryStore.Save(new([child with { Parent = null, RdpPerformance = new(ColorDepth: 12) }])));
    Console.WriteLine("PASS XML and CSV RDP display, graphics, administration and JSON round trip");

    var audioXml = Path.Combine(directory.FullName, "audio.xml");
    File.WriteAllText(audioXml, """
        <Connections>
          <Node Type="Container" Name="Audio" Protocol="RDP" RedirectSound="DoNotPlay" SoundQuality="High">
            <Node Type="Connection" Name="Inherited" RedirectSound="BringToThisComputer" InheritRedirectSound="True"
                  SoundQuality="Dynamic" InheritSoundQuality="True"/>
            <Node Type="Connection" Name="Remote" RedirectSound="LeaveAtRemoteComputer" SoundQuality="Medium"/>
            <Node Type="Connection" Name="Unrecognized quality" SoundQuality="Medium, High"/>
          </Node>
        </Connections>
        """);
    var audioDiagnostics = new ImportDiagnostics();
    var audioEntries = ConnectionImport.Read(audioXml, [], audioDiagnostics);
    var inheritedAudio = ConnectionStore.Resolve(audioEntries[1], audioEntries);
    var remoteAudio = ConnectionStore.Resolve(audioEntries[2], audioEntries);
    Require(inheritedAudio.RdpAudioPlayback == RdpAudioPlayback.Disabled && inheritedAudio.RdpAudioQuality == RdpAudioQuality.High,
        "XML playback and quality inherit independently from the folder");
    Require(remoteAudio.RdpAudioPlayback == RdpAudioPlayback.Remote && remoteAudio.RdpAudioQuality == RdpAudioQuality.Medium,
        "XML playback and quality can explicitly override the folder");
    Require(audioEntries[3].RdpAudioQuality is null && audioDiagnostics.Messages.Single().Contains("播放音质无法识别"),
        "XML reports invalid audio quality");

    var audioCsv = Path.Combine(directory.FullName, "audio.csv");
    File.WriteAllText(audioCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;RedirectSound;InheritRedirectSound;SoundQuality;InheritSoundQuality\n"
        + "Folder;1;;Container;;RDP;DoNotPlay;False;1;False\n"
        + "Local;2;1;Connection;localhost;RDP;0;False;2;True\n");
    var importedAudio = ConnectionCsv.Read(audioCsv, []).Select(row => row.Entry).ToList();
    recoveryStore.Save(new(importedAudio));
    var savedAudio = recoveryStore.Load(out _).Entries;
    var localAudio = ConnectionStore.Resolve(savedAudio[1], savedAudio);
    Require(savedAudio.SequenceEqual(importedAudio) && localAudio.RdpAudioPlayback == RdpAudioPlayback.Local
        && localAudio.RdpAudioQuality == RdpAudioQuality.Medium, "CSV preserves explicit local playback and inherited quality through JSON");
    File.WriteAllText(audioCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;RedirectSound;InheritSoundQuality\n"
        + "Legacy;1;;Connection;localhost;RDP;DoNotPlay;False;\n");
    audioDiagnostics = new();
    var legacyAudio = ConnectionCsv.Read(audioCsv, [], audioDiagnostics).Single().Entry;
    Require(legacyAudio.RdpAudioPlayback == RdpAudioPlayback.Disabled && legacyAudio.RdpAudioQuality is null
        && audioDiagnostics.Messages.Single().Contains("CSV 未导出 RDP 播放音质"), "legacy CSV preserves silent playback and reports the missing quality column");
    File.WriteAllText(audioCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;RedirectSound;\n"
        + "Legacy;1;;Connection;localhost;RDP;LeaveAtRemoteComputer;\n");
    audioDiagnostics = new();
    var flatAudio = ConnectionCsv.Read(audioCsv, [], audioDiagnostics).Single().Entry;
    Require(flatAudio.RdpAudioPlayback == RdpAudioPlayback.Remote && audioDiagnostics.Messages.Single().Contains("CSV 未导出 RDP 播放音质"),
        "legacy CSV without inheritance columns still reports the missing quality column");
    Require(ConnectionStore.Resolve(child, [child]) is
        { RdpAudioPlayback: RdpAudioPlayback.Local, RdpAudioQuality: RdpAudioQuality.Dynamic }, "legacy ModernRemote profiles retain audio defaults");
    Reject(() => recoveryStore.Save(new([child with { Parent = null, RdpAudioPlayback = (RdpAudioPlayback)9 }])));
    Console.WriteLine("PASS RDP audio playback, quality, inheritance and legacy CSV diagnostics");

    var idlePath = Path.Combine(directory.FullName, "idle.xml");
    File.WriteAllText(idlePath, """
        <Connections>
          <Node Type="Container" Name="Office" RDPMinutesToIdleTimeout="10" RDPAlertIdleTimeout="True">
            <Node Type="Connection" Name="Inherited" RDPMinutesToIdleTimeout="0" InheritRDPMinutesToIdleTimeout="True" RDPAlertIdleTimeout="False" InheritRDPAlertIdleTimeout="True" />
            <Node Type="Connection" Name="Disabled" RDPMinutesToIdleTimeout="0" RDPAlertIdleTimeout="False" />
            <Node Type="Connection" Name="Invalid" RDPMinutesToIdleTimeout="241" RDPAlertIdleTimeout="Maybe" />
          </Node>
        </Connections>
        """);
    var idleDiagnostics = new ImportDiagnostics();
    var idleEntries = ConnectionImport.Read(idlePath, [], idleDiagnostics);
    Require(ConnectionStore.Resolve(idleEntries[1], idleEntries) is { RdpIdleMinutes: 10, RdpAlertOnIdle: true }, "XML idle controls independently inherit");
    Require(ConnectionStore.Resolve(idleEntries[2], idleEntries) is { RdpIdleMinutes: 0, RdpAlertOnIdle: false }, "explicit zero and false override inherited idle settings");
    Require(idleDiagnostics.Messages.Count() == 2 && idleEntries[3] is { RdpIdleMinutes: null, RdpAlertOnIdle: null }, "invalid idle settings are reported");
    idlePath = Path.ChangeExtension(idlePath, "csv");
    File.WriteAllText(idlePath, "Name;Id;Parent;NodeType;Hostname;Protocol;RDPMinutesToIdleTimeout;InheritRDPMinutesToIdleTimeout;RDPAlertIdleTimeout;InheritRDPAlertIdleTimeout\n"
        + "Site;1;;Container;;RDP;240;False;True;False\n"
        + "Desktop;2;1;Connection;localhost;RDP;;True;False;False\n");
    recoveryStore.Save(new(ConnectionCsv.Read(idlePath, []).Select(row => row.Entry).ToList()));
    var savedIdle = recoveryStore.Load(out _).Entries;
    Require(savedIdle[1] is { RdpIdleMinutes: null, RdpAlertOnIdle: false }
        && ConnectionStore.Resolve(savedIdle[1], savedIdle) is { RdpIdleMinutes: 240, RdpAlertOnIdle: false }, "CSV idle settings survive JSON round trip");
    File.WriteAllText(idlePath, "Name;Id;Parent;NodeType;Hostname;Protocol;InheritRDPMinutesToIdleTimeout;InheritRDPAlertIdleTimeout\n"
        + "Desktop;1;;Connection;localhost;RDP;False;False;\n");
    idleDiagnostics = new();
    var lostIdle = ConnectionCsv.Read(idlePath, [], idleDiagnostics).Single().Entry;
    Require(idleDiagnostics.Messages.Single().Contains("CSV 缺少 RDP 空闲断开设置")
        && ConnectionStore.Resolve(lostIdle, [lostIdle]) is { RdpIdleMinutes: 0, RdpAlertOnIdle: false }, "legacy CSV only carries inheritance flags");
    Reject(() => recoveryStore.Save(new([child with { Parent = null, RdpIdleMinutes = -1 }])));
    Console.WriteLine("PASS XML and CSV RDP idle time, alerts, validation and JSON round trip");

    var routingXml = Path.Combine(directory.FullName, "route.xml");
    File.WriteAllText(routingXml, """
        <Connections>
          <Node Type="Container" Name="Broker" Protocol="RDP" LoadBalanceInfo="tsv://测试A &#xD;&#xA;">
            <Node Type="Connection" Name="Inherited" InheritLoadBalanceInfo="True" LoadBalanceInfo="ignored" />
            <Node Type="Connection" Name="Default" LoadBalanceInfo="" />
            <Node Type="Connection" Name="Invalid" LoadBalanceInfo="line1&#xA;line2" />
          </Node>
        </Connections>
        """);
    var routingDiagnostics = new ImportDiagnostics();
    var routingEntries = ConnectionImport.Read(routingXml, [], routingDiagnostics);
    Require(ConnectionStore.Resolve(routingEntries[1], routingEntries).RdpLoadBalanceInfo == "tsv://测试A ",
        "XML RDP routes inherit and preserve trailing spaces before the terminator");
    Require(ConnectionStore.Resolve(routingEntries[2], routingEntries).RdpLoadBalanceInfo.Length == 0,
        "XML blank RDP route overrides inheritance");
    Require(routingDiagnostics.Messages.Single().Contains("负载均衡令牌无效") && routingEntries[3].RdpLoadBalanceInfo is null,
        "multi-line RDP route reports a fallback");
    var routingCsv = Path.Combine(directory.FullName, "route.csv");
    File.WriteAllText(routingCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;LoadBalanceInfo;InheritLoadBalanceInfo\n"
        + "Broker;1;;Container;;RDP;tsv://测试A;False\n"
        + "Desktop;2;1;Connection;localhost;RDP;;True\n"
        + "Direct;3;1;Connection;localhost;RDP;;False\n");
    recoveryStore.Save(new(ConnectionCsv.Read(routingCsv, []).Select(row => row.Entry).ToList()));
    var migratedRoutes = recoveryStore.Load(out _).Entries;
    Require(ConnectionStore.Resolve(migratedRoutes[1], migratedRoutes).RdpLoadBalanceInfo == "tsv://测试A"
        && ConnectionStore.Resolve(migratedRoutes[2], migratedRoutes).RdpLoadBalanceInfo == "",
        "CSV RDP routing settings survive JSON round trip");
    Require(RdpRoutingToken.IsValid(new string('a', RdpRoutingToken.MaxBytes))
        && !RdpRoutingToken.IsValid(new string('测', RdpRoutingToken.MaxBytes)), "routing limit counts UTF-8 bytes");
    Reject(() => recoveryStore.Save(new([child with { Parent = null, RdpLoadBalanceInfo = "invalid\rroute" }])));
    Console.WriteLine("PASS XML and CSV RDP routing token, inheritance, explicit default, invalid input and JSON round trip");

    var authXml = Path.Combine(directory.FullName, "server-auth.xml");
    File.WriteAllText(authXml, """
        <Connections>
          <Node Type="Container" Name="Broker" Protocol="RDP" RDPAuthenticationLevel="AuthRequired" UseCredSsp="True">
            <Node Type="Connection" Name="Inherited" InheritRDPAuthenticationLevel="True" RDPAuthenticationLevel="NoAuth" />
            <Node Type="Connection" Name="Warn" RDPAuthenticationLevel="WarnOnFailedAuth" />
            <Node Type="Connection" Name="Legacy" RDPAuthenticationLevel="NoAuth" UseCredSsp="False" />
          </Node>
        </Connections>
        """);
    var authenticationDiagnostics = new ImportDiagnostics();
    var authEntries = ConnectionImport.Read(authXml, [], authenticationDiagnostics);
    Require(ConnectionStore.Resolve(authEntries[1], authEntries).RdpServerAuthentication == RdpServerAuthentication.Require,
        "inherited strict certificate verification is preserved");
    Require(ConnectionStore.Resolve(authEntries[2], authEntries).RdpServerAuthentication == RdpServerAuthentication.Warn,
        "an explicit warning option overrides its parent");
    Require(ConnectionStore.Resolve(authEntries[3], authEntries).RdpServerAuthentication == RdpServerAuthentication.Require
        && authenticationDiagnostics.Messages.Count() == 2, "legacy disabled checks report the change and keep the inherited policy");
    var authCsv = Path.Combine(directory.FullName, "server-auth.csv");
    File.WriteAllText(authCsv, "Name;Id;Parent;NodeType;Hostname;Protocol;RDPAuthenticationLevel;InheritRDPAuthenticationLevel\n"
        + "Required;1;;Connection;localhost;RDP;1;False\n"
        + "Unknown;2;;Connection;localhost;RDP;unknown;False\n"
        + "Legacy;3;;Connection;localhost;RDP;0;False\n");
    recoveryStore.Save(new(ConnectionCsv.Read(authCsv, []).Select(row => row.Entry).ToList()));
    var reloadedAuth = recoveryStore.Load(out _).Entries;
    Require(reloadedAuth[0].RdpServerAuthentication == RdpServerAuthentication.Require &&
        reloadedAuth[1].RdpServerAuthentication == RdpServerAuthentication.Require, "strict and unrecognized authentication survive the JSON round trip");
    Require(ConnectionStore.Resolve(reloadedAuth[2], reloadedAuth).RdpServerAuthentication == RdpServerAuthentication.Warn,
        "legacy disabled verification without a parent resolves to the warning policy");
    Reject(() => recoveryStore.Save(new([child with { Parent = null, RdpServerAuthentication = (RdpServerAuthentication)0 }])));
    Console.WriteLine("PASS XML and CSV RDP server authentication, migration of legacy settings, and JSON round trip");

    var gatewayAccountCsv = Path.Combine(directory.FullName, "gateway-account.csv");
    File.WriteAllText(gatewayAccountCsv,
        "Name;Id;Parent;NodeType;Hostname;Protocol;RDGatewayUseConnectionCredentials;RDGatewayUsername;RDGatewayDomain;RDGatewayPassword\n"
        + "Separate;1;;Connection;desktop.example.test;RDP;No;relay;EDGE;synthetic-gateway\n"
        + "Reuse;2;;Connection;desktop.example.test;RDP;Yes;relay;EDGE;unused-synthetic-gateway\n"
        + "Inherit;3;;Connection;desktop.example.test;RDP;;;;\n");
    var accounts = ConnectionCsv.Read(gatewayAccountCsv, []);
    Require(accounts[0].GatewayPassword == "synthetic-gateway" && accounts[0].Entry.GatewayUser == "relay"
        && accounts[0].Entry.GatewayAuthentication == RdpGatewayAuthentication.Separate, "CSV independent gateway credentials");
    Require(accounts[1].Entry.GatewayAuthentication == RdpGatewayAuthentication.SameAsHost && accounts[1].GatewayPassword is null,
        "CSV reuse keeps the source selection and skips unused gateway password");
    var bothCredentials = accounts[0].Entry with { Credential = Guid.NewGuid(), GatewayCredential = Guid.NewGuid() };
    var exported = Path.Combine(directory.FullName, "gateway-account.json");
    ConnectionStore.Write(exported, new([bothCredentials]));
    var importedAccount = ConnectionImport.ReadModern(exported, []).Single();
    Require(importedAccount.Credential is null && importedAccount.GatewayCredential is null && importedAccount.RequiresPassword
        && importedAccount.GatewayRequiresPassword, "JSON import requires both passwords to be rebound");
    Console.WriteLine("PASS gateway authentication mapping, inheritance, and independent credential references");

    if (args is [var upstreamFixture])
    {
        var upstream = ConnectionImport.Read(upstreamFixture, []);
        Require(upstream.Count == 18 && upstream.Count(entry => entry.Folder) == 6, "upstream v2.6 hierarchy");
        var upstreamSsh = upstream.Single(entry => entry.Name == "Connection1.3");
        Require(upstreamSsh.Protocol == "SSH" && upstream.FolderPath(upstreamSsh.Parent) == "Folder1", "upstream SSH2 mapping");
        var upstreamChild = upstream.Single(entry => entry.Name == "InheritUsernameConnection");
        Require(upstreamChild.User is null && ConnectionStore.Resolve(upstreamChild, upstream).User == "userFolder2", "upstream username inheritance");
        Require(upstreamChild.RdpAudioPlayback == RdpAudioPlayback.Disabled && upstreamChild.RdpAudioQuality == RdpAudioQuality.Dynamic,
            "upstream v2.6 silent playback and dynamic quality are preserved");
        Require(upstreamChild.RdpPerformance == new RdpPerformance(16, false, false, false, false, false),
            "upstream v2.6 desktop appearance and bitmap cache settings are preserved");
        Require(upstreamChild is { Description: "", UserField: "" }, "upstream v2.6 blank description and user field are preserved");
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
