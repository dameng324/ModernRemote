import base64
import json
import os
import subprocess
import tempfile
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

root = Path(__file__).resolve().parents[1]
(root / 'artifacts').mkdir(exist_ok=True)
profile = Path(tempfile.mkdtemp(prefix='workspace-headless-', dir=root / 'artifacts'))
with (root / 'artifacts/workspace-mcp-stderr.log').open('w', encoding='utf-8') as log:
    proc = subprocess.Popen(
        ['dotnet', 'tool', 'run', 'awaui', 'debug', 'mcp', '--project', str(root / 'src/ModernRemote.Windows/ModernRemote.Windows.csproj'), '--headless', '--no-watch', '--startup-timeout', '60000'],
        stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=log, text=True, encoding='utf-8', bufsize=1,
        env={**os.environ, 'MODERNREMOTE_DATA_DIR': str(profile),
             'NO_PROXY': '127.0.0.1,localhost',
             'MODERNREMOTE_PREVIEW_CONSENT': 'Canceled,Unavailable,Verified,Unavailable'},
    )
    request_id = 0

    def call(method, params):
        global request_id
        request_id += 1
        proc.stdin.write(json.dumps({'jsonrpc': '2.0', 'id': request_id, 'method': method, 'params': params}) + '\n')
        proc.stdin.flush()
        for line in proc.stdout:
            message = json.loads(line)
            if message.get('id') == request_id:
                if 'error' in message or message.get('result', {}).get('isError'):
                    raise RuntimeError(message)
                return message['result']
        raise RuntimeError(f'No response to {method}')

    def tool(name, **args):
        return call('tools/call', {'name': name, 'arguments': args})

    try:
        hello = call('initialize', {'protocolVersion': '2024-11-05', 'capabilities': {}, 'clientInfo': {'name': 'modernremote-probe', 'version': '1.0'}})
        print('server:', hello['serverInfo'])
        proc.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n')
        proc.stdin.flush()
        print('tools:', len(call('tools/list', {})['tools']))
        tool('wait_frames', frames=2)
        def read():
            return json.dumps(json.loads(tool('get_tree')['content'][0]['text']), ensure_ascii=False)

        def wait_for(text, seconds=3):
            deadline = time.monotonic() + seconds
            while time.monotonic() < deadline:
                state = read()
                if text in state:
                    return state
                time.sleep(0.05)
            raise AssertionError(f'Missing workspace state: {text}')

        def shot(name):
            image = next(item['data'] for item in tool('screenshot')['content'] if item['type'] == 'image')
            path = root / 'artifacts' / name
            path.write_bytes(base64.b64decode(image))
            assert path.read_bytes().startswith(b'\x89PNG\r\n\x1a\n')

        def row_control(name, control):
            nodes = json.loads(read())['nodes']
            by_ref = {node['ref']: node for node in nodes}
            row = next(node for node in nodes if 'tree-label' in node.get('classes', '').split() and node.get('text') == name)
            while 'tree-row' not in row.get('classes', '').split():
                row = by_ref[row['parent']]
            def belongs(node):
                parent = node.get('parent')
                while parent in by_ref:
                    if parent == row['ref']:
                        return True
                    parent = by_ref[parent].get('parent')
                return False
            return next(node['ref'] for node in nodes if control in node.get('classes', '').split() and belongs(node))

        def connection_action(name, action='tree-edit'):
            if action == 'tree-select':
                control = row_control(name, action)
                tool('click', target=control)
                return control
            tool('click', target=row_control(name, 'tree-menu-trigger'))
            wait_for(action)
            tool('click', target=f'.{action}')

        def add_action(action):
            tool('click', target='.add-menu-trigger')
            wait_for(action)
            tool('click', target=f'.{action}')

        def session_menu():
            tool('click', target='.session-tab-frame[data-active="true"] .session-menu-trigger')
            wait_for('reconnect-session')

        def session_action(action):
            session_menu()
            tool('click', target=f'.{action}')

        def folder_is_expanded(name):
            nodes = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
            button = next(node for node in nodes if node['role'] == 'button' and node.get('name') == name)
            return 'Expanded' in (button.get('states') or '')

        def tab_names():
            nodes = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
            return [node['name'] for node in nodes if node.get('name', '').startswith(('RDP · ', '终端 · '))
                    and not node['name'].endswith('的会话操作') and node['role'] == 'button']

        def visible_tab(name):
            return next(node['parent'] for node in json.loads(read())['nodes']
                        if node.get('text') == name and 'session-tab-label' in node.get('classes', '').split())

        def badges(target):
            nodes = json.loads(tool('get_tree', target=target)['content'][0]['text'])['nodes']
            return [node['text'] for node in nodes if 'connection-badge' in node.get('classes', '').split()]

        tree = read()
        assert '部署服务器' in tree and 'Windows 工作站' in tree and 'window-titlebar' in tree and 'command-bar' not in tree, tree[:1600]
        assert badges(row_control('Windows 工作站', 'tree-select')) == ['RDP']
        assert badges(row_control('部署服务器', 'tree-select')) == ['SSH']
        assert '临时连接' in json.dumps(json.loads(tool('get_accessibility_tree')['content'][0]['text']), ensure_ascii=False)
        shot('workspace-dark.png')
        tool('click', target='.add-menu-trigger')
        wait_for('open-quick-connect')
        shot('workspace-add-menu-wide.png')
        tool('press_key', key='Escape')
        for region in ('minimize', 'maximize', 'close'):
            button = f'.window-{region}'
            before = json.loads(tool('get_computed_style', target=button)['content'][0]['text'])['styles']
            tool('hover', target=button)
            after = json.loads(tool('get_computed_style', target=button)['content'][0]['text'])['styles']
            expect = 'rgb(196, 43, 28)' if region == 'close' else 'rgb(43, 57, 72)'
            assert before['background-color'] != after['background-color'] == expect, f'Missing caption hover: {region}'
        shot('workspace-caption-hover.png')
        tool('click', target='.connection-search')
        tool('type_text', target='.connection-search', text='部署')
        tree = read()
        assert '部署服务器' in tree and 'Windows 工作站' not in tree, tree[:1600]
        tool('click', target=row_control('部署服务器', 'tree-menu-trigger'))
        wait_for('tree-open')
        dark_menu = json.loads(tool('get_computed_style', target='.tree-edit')['content'][0]['text'])['styles']
        assert dark_menu['color'] == 'rgb(227, 235, 243)', dark_menu
        shot('workspace-sidebar-menu-wide.png')
        tool('click', target='.tree-open')
        assert '终端 · 部署服务器' in tab_names()
        assert 'send-ctrl-alt-del' not in read()
        add_action('open-quick-connect')
        tool('click', target='.protocol-option[data-protocol="TERMINAL"]')
        tool('click', target='.quick-terminal-command')
        tool('type_text', target='.quick-terminal-command', text='ssh -p 2200 temp.example.test')
        tool('click', target='.quick-connect')
        assert '终端 · ssh' in tab_names()
        shot('workspace-tabs-dark-wide.png')
        terminal_tabs = tab_names()
        terminal_surface = next(node['ref'] for node in json.loads(read())['nodes'] if 'terminal-viewport' in node.get('classes', '').split())
        tool('click', target='.toggle-theme')
        tool('wait_frames', frames=2)
        assert tab_names() == terminal_tabs and terminal_surface in read()
        shot('workspace-terminal-theme-light-wide.png')
        tool('resize', width=820, height=590)
        tool('wait_frames', frames=2)
        tool('hover', target='.window-maximize')
        style = json.loads(tool('get_computed_style', target='.window-maximize')['content'][0]['text'])['styles']
        assert style['background-color'] == 'rgb(220, 229, 238)'
        tool('hover', target='.window-close')
        style = json.loads(tool('get_computed_style', target='.window-close')['content'][0]['text'])['styles']
        assert style['background-color'] == 'rgb(196, 43, 28)' and style['color'] == 'rgb(255, 255, 255)'
        shot('workspace-light-compact.png')
        tool('hover', target='.session-surface')
        shot('workspace-tabs-light-compact.png')
        tool('click', target=row_control('部署服务器', 'tree-select'))
        tool('press_key', key='Shift+F10')
        wait_for('tree-duplicate')
        light_menu = json.loads(tool('get_computed_style', target='.tree-edit')['content'][0]['text'])['styles']
        assert light_menu['color'] == 'rgb(24, 39, 56)', light_menu
        shot('workspace-sidebar-menu-compact.png')
        tool('press_key', key='Escape')
        tool('wait_frames', frames=3)
        assert 'tree-duplicate' not in read()
        add_action('add-connection')
        tool('click', target='.editor-name')
        tool('type_text', target='.editor-name', text='新测试服务器')
        tool('click', target='.editor-host')
        tool('type_text', target='.editor-host', text='test.example.test')
        shot('workspace-editor-compact.png')
        assert 'editor-password' not in read()
        tool('click', target='.remember-password')
        tool('click', target='.save-connection')
        assert '请输入要记住的新密码' in read()
        tool('click', target='.editor-password')
        tool('type_text', target='.editor-password', text='Synthetic workspace password')
        assert 'Synthetic workspace password' not in tool('get_accessibility_tree')['content'][0]['text']
        shot('workspace-password-compact.png')
        tool('click', target='.save-connection')
        assert '已保存连接' in read()
        add_action('add-connection')
        tool('click', target='.cancel-dialog')
        csv = root / 'artifacts' / 'workspace-mremoteng-test.csv'
        csv.write_text('Name;Id;Parent;NodeType;Hostname;Protocol;Password;PuttySession;InheritSoundQuality;InheritProtocol\n'
                       'Migrated folder;folder;root;Container;;SSH2;;;False;False;\n'
                       '"Migrated; server";server;folder;Connection;ssh.example.test;SSH2;fixture-only;Ops;False;True;\n'
                       'Legacy desktop;legacy;folder;Connection;legacy.example.test;VNC;;;False;False;\n', encoding='utf-8')
        tool('click', target='.import-connections')
        tool('click', target='.connection-file-path')
        tool('type_text', target='.connection-file-path', text=str(csv))
        tool('click', target='.confirm-file-action')
        state = read()
        assert all(label in state for label in ('导入结果', '导入 3 项', '已迁移 1 个密码', '使用旧 PuTTY 设置', 'VNC',
                                                'CSV 未导出 RDP 播放音质'))
        assert 'fixture-only' not in state and 'fixture-only' not in tool('get_accessibility_tree')['content'][0]['text']
        shot('workspace-import-result-compact.png')
        tool('click', target='.close-import-result')
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('press_key', key='Backspace')
        tree = read()
        assert 'Migrated folder' in tree and 'Migrated; server' in tree and 'fixture-only' not in tree
        tool('resize', width=1100, height=860)

        xml = root / 'artifacts' / 'workspace-mremoteng-test.xml'
        xml.write_text('''<Connections ConfVersion="2.6">
          <Node Name="Protected folder" Type="Container" Protocol="RDP" Hostname="inherited.example.test" Password="protected-fixture" RedirectSound="DoNotPlay" SoundQuality="High" Expanded="False"
                Colors="Colors24Bit" CacheBitmaps="False" DisplayWallpaper="False" DisplayThemes="True" EnableFontSmoothing="True" EnableDesktopComposition="False"
                RDPMinutesToIdleTimeout="15" RDPAlertIdleTimeout="True" Descr="Moonstone downtime&#10;周三维护窗口" UserField="OPS-101">
            <Node Name="Build desktop" Type="Connection" Hostname="build.example.test" InheritHostname="True" InheritPassword="True" InheritRedirectSound="True" InheritSoundQuality="True" Colors="Colors16Bit" InheritColors="True" InheritDescription="True" InheritUserField="True" />
            <Node Name="QA desktop" Type="Connection" Hostname="qa.example.test" InheritPassword="True" Descr="" InheritUserField="True" />
            <Node Name="Open desktop" Type="Connection" Hostname="" Password="" Descr="" UserField="" />
          </Node>
        </Connections>''', encoding='utf-8')
        tool('click', target='.import-connections')
        tool('click', target='.connection-file-path')
        tool('type_text', target='.connection-file-path', text=str(xml))
        tool('click', target='.confirm-file-action')
        state = read()
        assert '2 个连接需要重新输入密码 · Build desktop、QA desktop' in state
        assert 'protected-fixture' not in state
        shot('workspace-import-result-wide.png')
        tool('click', target='.close-import-result')
        assert not folder_is_expanded('Protected folder') and 'Build desktop' not in read()
        shot('workspace-folders-collapsed-wide.png')

        invalid_json = root / 'artifacts' / 'workspace-import-invalid.json'
        invalid_json.write_text('{"Entries": [', encoding='utf-8')
        tool('click', target='.import-connections')
        tool('click', target='.import-source-option[data-source="modernremote"]')
        tool('click', target='.connection-file-path')
        tool('type_text', target='.connection-file-path', text=str(invalid_json))
        tool('click', target='.confirm-file-action')
        assert 'JSON 无法作为 ModernRemote 连接文件读取' in read()
        tool('click', target='.cancel-dialog')

        broken_csv = root / 'artifacts' / 'workspace-import-invalid.csv'
        broken_csv.write_text('Name;Id;Parent;NodeType;Hostname;Protocol\n'
                              'Never added;bad;;Connection;test.example.test;RDP\n'
                              'Malformed;broken;;Connection;test.example.test;RDP;extra\n', encoding='utf-8')
        tool('click', target='.import-connections')
        tool('click', target='.connection-file-path')
        tool('type_text', target='.connection-file-path', text=str(broken_csv))
        tool('click', target='.confirm-file-action')
        state = read()
        assert 'CSV 第 3 行的列数与表头不一致' in state and 'Never added' not in state
        tool('click', target='.cancel-dialog')

        def option(group, value):
            tool('click', target=f'[data-option-group="{group}"] [data-value="{value}"]')

        def advanced(section):
            tool('click', target='.advanced-options')
            if section != 'display':
                option('高级选项', section)

        def complete_rdp_prompt():
            if 'rdp-connect-windows' in read():
                tool('click', target='.rdp-connect-windows')

        def enter(selector, text):
            tool('click', target=selector)
            tool('type_text', target=selector, text=text)

        def scroll_dialog_end():
            tool('scroll', target='.editor-body', deltaY=-590)
            time.sleep(0.35)

        def element_box(selector):
            return json.loads(tool('get_tree', target=selector)['content'][0]['text'])['nodes'][0]

        search_box = element_box('.connection-search')
        add_box = element_box('.add-menu-trigger')
        assert abs(search_box['height'] - add_box['height']) < 0.5, (search_box, add_box)
        menu_ref = row_control('Windows 工作站', 'tree-menu-trigger')
        menu = element_box(menu_ref)
        nodes = {node['ref']: node for node in json.loads(read())['nodes']}
        row = menu
        while 'tree-row' not in row.get('classes', '').split():
            row = nodes[row['parent']]
        assert abs(menu['y'] + menu['height'] / 2 - row['y'] - row['height'] / 2) < 1, (menu, row)
        tool('hover', target=menu_ref)
        shot('workspace-tree-menu-centered.png')

        def active_tab_frame(name):
            frame = '.session-tab-frame[data-active="true"]'
            label = element_box(frame + ' .session-tab-label')
            assert name in tab_names() and label['text'] == name.split(' · ', 1)[1], label
            return element_box(frame)

        def assert_tab_visible(name):
            tool('wait_frames', frames=3)
            strip = element_box('.session-tabs')
            frame = active_tab_frame(name)
            assert strip['x'] - 1 <= frame['x'] and frame['x'] + frame['width'] <= strip['x'] + strip['width'] + 1, (strip, frame)
            return frame

        def editor_chrome(height):
            header = element_box('.editor-heading')
            body = element_box('.editor-body')
            footer = element_box('.editor-footer')
            assert header['y'] >= 12 and footer['y'] + footer['height'] <= height - 11
            assert header['y'] + header['height'] <= body['y'] + 1
            assert body['y'] + body['height'] <= footer['y'] + 1
            for selector in ('.cancel-dialog', '.save-connection'):
                button = element_box(selector)
                assert footer['y'] <= button['y'] < button['y'] + button['height'] <= footer['y'] + footer['height']
            return (header['y'], footer['y'])

        def exported_entries():
            path = root / 'artifacts' / 'workspace-connections-export.json'
            path.unlink(missing_ok=True)
            tool('click', target='.export-connections')
            enter('.connection-file-path', str(path))
            tool('click', target='.confirm-file-action')
            assert '已导出连接配置' in read()
            return json.loads(path.read_text(encoding='utf-8'))['Entries']

        def exported_entry(name):
            return next(entry for entry in exported_entries() if entry['Name'] == name)

        for name, width, height, label in (('connections.json', 1100, 860, 'wide'),
                                           ('connections.json.bak', 820, 590, 'compact')):
            tool('resize', width=width, height=height)
            tool('click', target='.export-connections')
            owned_file = profile / name
            owned_file.write_text('synthetic saved profile', encoding='utf-8')
            enter('.connection-file-path', str(owned_file))
            tool('click', target='.confirm-file-action')
            wait_for('请选择新路径，导出文件不能覆盖当前连接文件或其备份。')
            assert owned_file.read_text(encoding='utf-8') == 'synthetic saved profile'
            shot(f'workspace-export-protected-{label}.png')
            if name == 'connections.json':
                tool('click', target='.cancel-dialog')
        copy = profile / 'separate-export.json'
        tool('click', target='.connection-file-path')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-file-path', text=str(copy))
        tool('click', target='.confirm-file-action')
        wait_for('已导出连接配置。')
        assert json.loads(copy.read_text(encoding='utf-8'))['Entries']
        tool('resize', width=1100, height=860)

        assert exported_entry('Migrated; server')['PuttySession'] == 'Ops'
        connection_action('Migrated; server')
        a11y = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert any(node.get('name') == '例如 powershell、cmd 或 ssh workbox' and node['role'] == 'textbox' for node in a11y)
        assert '使用旧 PuTTY 设置' in read()
        shot('workspace-terminal-migration-wide.png')
        tool('resize', width=820, height=590)
        tool('wait_frames', frames=2)
        shot('workspace-terminal-migration-compact.png')
        tool('click', target='.editor-terminal-command')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-terminal-command', text='ssh qa-terminal')
        tool('click', target='.save-connection')
        assert exported_entry('Migrated; server')['TerminalCommand'] == 'ssh qa-terminal'
        tool('resize', width=1100, height=860)

        connection_action('新测试服务器')
        state = read()
        assert '密码 · 已保存' in state and 'Synthetic workspace password' not in state
        tool('click', target='.remove-password')
        tool('click', target='.save-connection')
        connection_action('新测试服务器')
        state = read()
        assert '密码 · 无' in state and 'show-password' not in state
        tool('click', target='.cancel-dialog')

        connection_action('新测试服务器')
        advanced('connection')
        option('RD Gateway', 'Always')
        assert '始终使用网关' in read()
        tool('click', target='.save-connection')
        connection_action('新测试服务器', 'tree-open')
        assert '已启用 RD Gateway，请在连接属性中填写网关地址' in read()
        tool('click', target='.acknowledge-connect-failure')

        connection_action('新测试服务器')
        advanced('connection')
        enter('.editor-gateway', 'gateway.example.test')
        option('RD Gateway', 'Detect')
        option('高级选项', 'devices')
        for device in ('打印机', '串口和并口', '智能卡', '将 Windows 组合键发送到远端'):
            tool('click', target=f'.rdp-toggle[aria-label="{device}"]')
        tool('click', target='.save-connection')
        profile_device = exported_entry('新测试服务器')
        assert profile_device['GatewayMode'] == 'Detect'
        assert all(profile_device[key] for key in ('RedirectPrinters', 'RedirectPorts', 'RedirectSmartCards', 'RedirectKeys'))
        connection_action('新测试服务器')
        advanced('devices')
        shot('workspace-rdp-options.png')
        tool('resize', width=820, height=590)
        for _ in range(7):
            tool('press_key', key='Tab')
        shot('workspace-rdp-options-compact.png')
        tool('resize', width=1100, height=860)
        tool('click', target='.cancel-dialog')

        connection_action('Migrated; server')
        assert 'fixture-only' not in read()
        tool('click', target='.show-password')
        assert 'fixture-only' not in wait_for('已取消 Windows Hello 验证')
        tool('click', target='.copy-password')
        assert '密码已复制' not in wait_for('当前无法使用 Windows Hello 验证')
        tool('click', target='.show-password')
        wait_for('fixture-only')
        assert 'fixture-only' not in wait_for('密码已隐藏', seconds=17)
        tool('click', target='.copy-password')
        assert 'fixture-only' not in wait_for('密码已复制')
        tool('click', target='.show-password')
        tool('click', target='.cancel-dialog')
        connection_action('Migrated; server')
        time.sleep(0.5)
        assert 'fixture-only' not in read()
        tool('click', target='.cancel-dialog')

        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Migrated folder')
        add_action('add-connection')
        assert '目录 · 根目录' in read() and 'choose-parent' not in read()
        tool('click', target='.cancel-dialog')
        connection_action('Migrated folder', 'tree-add-folder')
        enter('.editor-name', '运维组')
        assert 'advanced-options' not in read() and 'editor-user' not in read()
        tool('click', target='.save-connection')
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='运维组')
        connection_action('运维组', 'tree-add-connection')
        assert '目录 · Migrated folder / 运维组' in read() and 'choose-parent' not in read()
        enter('.editor-name', '目录里的连接')
        enter('.editor-host', 'nested.example.test')
        tool('click', target='.save-connection')
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='部署')
        connection_action('部署服务器')
        assert '目录 · 开发环境' in read() and 'choose-parent' not in read()
        tool('click', target='.editor-terminal-command')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-terminal-command', text='ssh ssh.example.test')
        tool('click', target='.save-connection')
        assert exported_entry('部署服务器')['TerminalCommand'] == 'ssh ssh.example.test'
        connection_action('部署服务器')
        shot('workspace-direct-properties-wide.png')

        tool('click', target='.editor-name')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-name', text='部署服务器 (更新)')
        tool('click', target='.save-connection')
        tool('click', target=visible_tab('部署服务器'))
        session_action('reconnect-session')
        assert tab_names() == ['终端 · 部署服务器 (更新)', '终端 · ssh']
        assert '2 个会话' in read()

        tool('press_key', key='Ctrl+PageDown')
        assert '终端已打开 · ssh' in read()
        tool('press_key', key='Ctrl+PageUp')
        assert '终端已打开 · 部署服务器 (更新)' in read()
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+T')
        assert 'workspace-dialog' in read()
        tool('click', target='.quick-connect')
        assert '请输入一行终端启动命令' in read() and 'workspace-dialog' in read()
        tool('press_key', key='Escape')
        assert 'workspace-dialog' not in read()

        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Windows')
        connection_action('Windows 工作站', 'tree-select')
        assert 'RDP · Windows 工作站' not in tab_names()
        tool('press_key', key='Enter')
        assert '输入 RDP 密码' in read() and '用户名 · 未配置' in read()
        tool('click', target='.cancel-dialog')
        assert 'RDP · Windows 工作站' not in tab_names()
        tool('press_key', key='Enter')
        complete_rdp_prompt()
        assert '已连接 · 已登录 · desktop.example.test:3389' in read()
        tool('resize', width=700, height=520)
        tool('wait_frames', frames=2)
        rdp_name = 'RDP · Windows 工作站'
        before_scroll = assert_tab_visible(rdp_name)['x']
        tool('scroll', target='.session-tabs', deltaY=420)
        tool('wait_frames', frames=2)
        assert active_tab_frame(rdp_name)['x'] > before_scroll, 'Manual scrolling can move the active tab out of view'
        tool('press_key', key='Ctrl+PageDown')
        assert_tab_visible('终端 · 部署服务器 (更新)')
        tool('press_key', key='Ctrl+PageUp')
        assert_tab_visible(rdp_name)
        status = element_box('.session-state text')
        assert status['y'] > 480 and status['text'] == '已连接 · 已登录 · desktop.example.test:3389', status
        shot('workspace-tabs-overflow-compact.png')
        session_menu()
        selected_frame = element_box('.session-tab-frame[data-active="true"]')
        menu_button = element_box('.session-tab-frame[data-active="true"] .session-menu-trigger')
        assert menu_button['y'] >= selected_frame['y'] and menu_button['y'] + menu_button['height'] <= selected_frame['y'] + selected_frame['height']
        assert '发送 Ctrl+Alt+Del 到远程会话' in json.dumps(
            json.loads(tool('get_accessibility_tree')['content'][0]['text']), ensure_ascii=False)
        shot('workspace-session-menu-compact.png')
        shot('workspace-rdp-keyboard-compact.png')
        tool('click', target='.send-ctrl-alt-del')
        wait_for('已向当前会话发送 Ctrl+Alt+Del')
        add_action('open-quick-connect')
        assert 'workspace-dialog' in read()
        tool('press_key', key='Escape')
        def session_surface_ref():
            return next(node['ref'] for node in json.loads(read())['nodes']
                        if 'session-surface' in node.get('classes', '').split())

        surface = session_surface_ref()
        session_menu()
        assert 'fullscreen-session' not in read() and 'focus-session' not in read()
        tool('press_key', key='Escape')
        assert 'connection-sidebar' in read() and session_surface_ref() == surface
        tool('press_key', key='Ctrl+PageUp')
        assert 'send-ctrl-alt-del' not in read() and '已登录' not in read()

        tool('resize', width=1180, height=940)
        connection_action('Windows 工作站')
        advanced('connection')
        option('RD Gateway', 'Always')
        enter('.editor-gateway', 'relay.example.test')
        option('网关认证', 'Separate')
        enter('.editor-gateway-user', 'gateway-user')
        enter('.editor-gateway-domain', 'EDGE')
        tool('click', target='.remember-gateway-password')
        enter('.editor-gateway-password', 'Synthetic gateway password')
        assert 'Synthetic gateway password' not in tool('get_accessibility_tree')['content'][0]['text']
        tool('click', target='.save-connection')
        connection_action('Windows 工作站')
        advanced('connection')
        state = read()
        a11y = tool('get_accessibility_tree')['content'][0]['text']
        editor_chrome(940)
        shot('workspace-gateway-credentials-wide.png')
        missing = [label for label in ('网关密码 · 已保存', '独立网关凭据', '网关用户名', '网关域') if label not in state and label not in a11y]
        assert not missing, missing
        assert 'Synthetic gateway password' not in state
        tool('click', target='.show-gateway-password')
        wait_for('Synthetic gateway password')
        tool('click', target='.advanced-options')
        assert 'Synthetic gateway password' not in read()
        tool('click', target='.advanced-options')
        tool('resize', width=820, height=590)
        chrome_before_scroll = editor_chrome(590)
        gateway_before_scroll = element_box('.show-gateway-password')
        tool('scroll', target='.editor-body', deltaY=-530)
        time.sleep(0.35)
        tool('wait_frames', frames=2)
        gateway_button = element_box('.show-gateway-password')
        body = element_box('.editor-body')
        assert gateway_button['y'] < gateway_before_scroll['y']
        assert body['y'] <= gateway_button['y'] and gateway_button['y'] + gateway_button['height'] <= body['y'] + body['height']
        assert editor_chrome(590) == chrome_before_scroll
        shot('workspace-gateway-credentials-compact.png')
        tool('resize', width=700, height=520)
        editor_chrome(520)
        tool('resize', width=1180, height=940)
        tool('click', target='.remove-gateway-password')
        tool('click', target='.save-connection')
        connection_action('Windows 工作站')
        advanced('connection')
        assert '网关密码 · 无' in read() and 'show-gateway-password' not in read()
        scroll_dialog_end()
        option('高级选项', 'display')
        tool('click', target='.rdp-toggle[aria-label="自动调整分辨率"]')
        option('高级选项', 'connection')
        tool('click', target='.rdp-toggle[aria-label="连接到管理会话"]')
        option('高级选项', 'display')
        option('桌面显示', 'Fixed')
        wait_for('固定分辨率')
        scroll_dialog_end()
        controls = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert any(node.get('name') == 'RDP 固定分辨率' and node['role'] == 'textbox' for node in controls)
        shot('workspace-rdp-display-wide.png')
        tool('resize', width=820, height=590)
        scroll_dialog_end()
        shot('workspace-rdp-display-compact.png')
        field = '.editor-display-size'
        tool('click', target=field)
        tool('press_key', key='Ctrl+A')
        tool('type_text', target=field, text='16x64')
        tool('click', target='.save-connection')
        wait_for('请输入有效的宽和高')
        editor_chrome(590)
        notice = element_box('.editor-notice')
        footer = element_box('.editor-footer')
        assert footer['y'] <= notice['y'] and notice['y'] + notice['height'] <= footer['y'] + footer['height']
        scroll_dialog_end()
        shot('workspace-editor-validation-compact.png')
        tool('click', target=field)
        tool('press_key', key='Ctrl+A')
        tool('type_text', target=field, text='1440x900')
        tool('click', target='.save-connection')
        wait_for('已保存连接')
        tool('resize', width=1180, height=940)
        connection_action('Windows 工作站')
        tool('click', target='.advanced-options')
        scroll_dialog_end()
        option('桌面显示', 'SmartSize')
        option('桌面显示', 'Fullscreen')
        assert '连接时全屏' in read()
        tool('click', target='.save-connection')
        connection_action('Windows 工作站', 'tree-open')
        assert 'RDP · Windows 工作站' in tab_names()
        assert 'add-menu-trigger' in read()
        session_action('reconnect-session')
        complete_rdp_prompt()
        assert 'add-menu-trigger' not in read()
        session_action('fullscreen-session')
        wait_for('add-menu-trigger')

        connection_action('Windows 工作站')
        advanced('connection')
        option('服务器身份验证', 'Require')
        enter('.editor-rdp-route', 'tsv://Fixture.1.测试')
        nodes = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert any(node.get('name') == 'RDP 负载均衡令牌' and node['role'] == 'textbox' for node in nodes)
        shot('workspace-rdp-route-wide.png')
        tool('resize', width=820, height=590)
        tool('scroll', target='.editor-body', deltaY=-320)
        time.sleep(0.35)
        route = json.loads(tool('get_tree', target='.editor-rdp-route')['content'][0]['text'])['nodes'][0]
        assert 12 <= route['y'] and route['y'] + route['height'] <= 578, route
        shot('workspace-rdp-route-compact.png')
        tool('resize', width=1180, height=940)
        tool('click', target='.save-connection')
        updated = exported_entry('Windows 工作站')
        assert updated['RdpLoadBalanceInfo'] == 'tsv://Fixture.1.测试' and updated['RdpServerAuthentication'] == 'Require'

        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Build desktop')
        assert 'Build desktop' in read()
        connection_action('Protected folder', 'tree-select')
        assert exported_entry('Protected folder')['Collapsed'] is True
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('press_key', key='Backspace')
        assert 'Build desktop' not in read() and not folder_is_expanded('Protected folder')
        connection_action('Protected folder', 'tree-select')
        assert 'Build desktop' in read() and folder_is_expanded('Protected folder')
        assert exported_entry('Protected folder').get('Collapsed', False) is False
        tool('resize', width=820, height=590)
        shot('workspace-folders-expanded-compact.png')
        tool('resize', width=1180, height=940)
        tool('click', target='.connection-search')
        tool('type_text', target='.connection-search', text='Build desktop')
        connection_action('Build desktop')
        tool('click', target='.advanced-options')
        scroll_dialog_end()
        controls = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert any(node.get('name') == '不播放' and node['role'] == 'radio' for node in controls)
        shot('workspace-rdp-audio-wide.png')
        tool('resize', width=820, height=590)
        scroll_dialog_end()
        option('声音播放', 'Local')
        option('本地播放音质', 'Dynamic')
        shot('workspace-rdp-audio-compact.png')
        tool('click', target='.save-connection')
        updated = exported_entry('Build desktop')
        assert updated['RdpAudioPlayback'] == 'Local' and updated['RdpAudioQuality'] == 'Dynamic'

        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='INHERITED.EXAMPLE.TEST')
        state = read()
        assert 'Build desktop' in state and 'QA desktop' not in state and 'Open desktop' not in state
        row = connection_action('Build desktop', 'tree-select')
        assert 'RDP · Build desktop' not in tab_names()
        tool('click', target=row)
        complete_rdp_prompt()
        state = read()
        assert tab_names().count('RDP · Build desktop') == 1 and '已连接 · 已登录 · inherited.example.test:3389' in state
        assert_tab_visible('RDP · Build desktop')
        shot('workspace-inherited-host-compact.png')

        connection_action('Build desktop', 'tree-open')
        assert tab_names().count('RDP · Build desktop') == 1
        assert_tab_visible('RDP · Build desktop')

        tool('resize', width=700, height=520)
        add_action('open-quick-connect')
        host = 'very-long-connection-name-for-the-tab-layout.department.internal.example.test'
        tool('click', target='.protocol-option[data-protocol="RDP"]')
        enter('.quick-host', host)
        tool('click', target='.quick-connect')
        assert_tab_visible(f'RDP · {host}')
        shot('workspace-active-tab-compact.png')
        session_action('close-session')
        assert_tab_visible('RDP · Build desktop')

        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Migrated folder')
        connection_action('Migrated folder', 'tree-select')
        tool('press_key', key='Ctrl+D')
        assert '已复制目录及其连接' in read()
        copies = exported_entries()
        source_folder = next(entry for entry in copies if entry['Name'] == 'Migrated folder')
        copied_folder = next(entry for entry in copies if entry['Name'] == 'Migrated folder（副本）')
        copied_nested = next(entry for entry in copies if entry['Name'] == '运维组' and entry['Parent'] == copied_folder['Id'])
        moved_copy = next(entry for entry in copies if entry['Name'] == '目录里的连接' and entry['Parent'] == copied_nested['Id'])
        source_entry = next(entry for entry in copies if entry['Name'] == 'Migrated; server' and entry['Parent'] == source_folder['Id'])
        copied_entry = next(entry for entry in copies if entry['Name'] == 'Migrated; server' and entry['Parent'] == copied_folder['Id'])
        assert copied_folder['Id'] != source_folder['Id'] and moved_copy['Id'] != copied_entry['Id']
        assert copied_entry['Id'] != source_entry['Id'] and copied_entry['Credential'] == source_entry['Credential']
        assert any(node.get('name') == 'Migrated folder的更多操作' and node['role'] == 'button'
                   for node in json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes'])
        shot('workspace-duplicate-compact.png')

        tool('resize', width=1180, height=940)
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Migrated; server')
        connection_action('Migrated; server', 'tree-select')
        connection_action('Migrated; server', 'tree-duplicate')
        assert '已复制连接' in read()
        single_copy = exported_entry('Migrated; server（副本）')
        assert single_copy['Parent'] == source_folder['Id'] and single_copy['Credential'] == source_entry['Credential']
        shot('workspace-duplicate-wide.png')

        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Build desktop')
        connection_action('Build desktop')
        tool('click', target='.advanced-options')
        scroll_dialog_end()
        option('高级选项', 'performance')
        scroll_dialog_end()
        graphics = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        names = {node.get('name') for node in graphics if node['role'] == 'button'}
        shot('workspace-rdp-performance-wide.png')
        tool('resize', width=820, height=590)
        scroll_dialog_end()
        option('颜色深度', '16')
        option('位图缓存', 'on')
        option('字体平滑', 'off')
        editor_chrome(590)
        shot('workspace-rdp-performance-compact.png')
        tool('click', target='.save-connection')
        graphics = exported_entry('Build desktop')['RdpPerformance']
        assert graphics['ColorDepth'] == 16 and graphics['CacheBitmaps'] is True and graphics['FontSmoothing'] is False
        assert graphics['Wallpaper'] is False and graphics['Themes'] is True and graphics['DesktopComposition'] is False

        tool('resize', width=1180, height=940)
        connection_action('Build desktop')
        tool('click', target='.advanced-options')
        option('高级选项', 'connection')
        scroll_dialog_end()
        nodes = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert {'空闲断开分钟数', '空闲断开提醒'}.issubset(
            {node.get('name') for node in nodes})
        shot('workspace-rdp-idle-wide.png')
        tool('resize', width=820, height=590)
        scroll_dialog_end()
        tool('click', target='.editor-idle-minutes')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-idle-minutes', text='241')
        tool('click', target='.save-connection')
        assert 'RDP 空闲断开时间须为 0 至 240 分钟' in read()
        tool('click', target='.editor-idle-minutes')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-idle-minutes', text='0')
        assert 'RDP 空闲断开时间须为 0 至 240 分钟' not in read()
        tool('click', target='.rdp-toggle[aria-label="空闲断开提醒"]')
        editor_chrome(590)
        shot('workspace-rdp-idle-compact.png')
        tool('click', target='.save-connection')
        idle = exported_entry('Build desktop')
        assert idle['RdpIdleMinutes'] == 0 and idle['RdpAlertOnIdle'] is False

        def search_rows(term):
            tool('click', target='.connection-search')
            tool('press_key', key='Ctrl+A')
            tool('type_text', target='.connection-search', text=term)
            return tool('get_tree', target='.connection-tree')['content'][0]['text']

        assert idle['Description'] == 'Moonstone downtime\n周三维护窗口' and idle['UserField'] == 'OPS-101'
        rows = search_rows('moonstone downtime')
        assert 'Build desktop' in rows and 'QA desktop' not in rows and 'Open desktop' not in rows
        tool('resize', width=1180, height=940)
        connection_action('Build desktop')
        nodes = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        names = {node.get('name') for node in nodes}
        assert '备注' in names and '自定义字段' not in names
        shot('workspace-metadata-wide.png')
        tool('resize', width=820, height=590)
        scroll_dialog_end()
        tool('click', target='.editor-description')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-description', text='Build maintenance')
        tool('press_key', key='Enter')
        tool('type_text', target='.editor-description', text='周五回归')
        editor_chrome(590)
        shot('workspace-metadata-compact.png')
        tool('click', target='.save-connection')
        note = exported_entry('Build desktop')
        assert note['Description'] == 'Build maintenance\n周五回归' and note['UserField'] == 'OPS-101'
        rows = search_rows('ops-101')
        assert 'Build desktop' in rows and 'QA desktop' in rows and 'Open desktop' not in rows
        assert 'Build desktop' in search_rows('周五回归')
        assert 'Build desktop' in search_rows('OPS-101')

        tool('resize', width=1180, height=940)
        add_action('open-quick-connect')
        choices = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        names = {node.get('name') for node in choices}
        assert {'RDP', '终端'}.issubset(names) and not {'SSH', 'TELNET', 'RLOGIN', 'RAW'} & names
        shot('workspace-protocol-picker-wide.png')
        tool('click', target='.cancel-dialog')
        tool('resize', width=820, height=590)

        add_action('open-quick-connect')
        tool('click', target='.protocol-option[data-protocol="TERMINAL"]')
        tool('click', target='.terminal-cmd')
        tool('click', target='.quick-connect')
        status = 'cmd · 终端已打开'
        wait_for('终端已打开 · cmd')
        accessible = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert any(node.get('name') == status for node in accessible)
        tool('scroll', target='.terminal-viewport', deltaY=-270)
        shot('workspace-terminal-compact.png')
        tool('click', target='.terminal-viewport')
        tool('press_key', key='Ctrl+F')
        wait_for('terminal-find-query')
        tool('type_text', target='.terminal-find-query', text='预览输出')
        wait_for('42 / 42')
        tool('press_key', key='Enter')
        wait_for('1 / 42')
        shot('workspace-terminal-find-first-compact.png')
        tool('press_key', key='Shift+Enter')
        wait_for('42 / 42')
        tool('click', target='.terminal-find-previous')
        wait_for('41 / 42')
        shot('workspace-terminal-find-compact.png')
        tool('click', target='.terminal-find-query')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.terminal-find-query', text='Definitely missing text')
        wait_for('未找到匹配项')
        tool('press_key', key='Escape')
        assert 'terminal-find-query' not in read()
        tool('resize', width=1180, height=940)
        shot('workspace-terminal-wide.png')
        tool('press_key', key='Shift+F10')
        wait_for('复制所选文字')
        menu = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        paste = next(node for node in menu if node.get('name') == '粘贴' and node['role'] == 'menuitem')
        assert 'Disabled' not in (paste.get('states') or ''), paste
        shot('workspace-terminal-clipboard-menu.png')
        tool('click', target='.terminal-find')
        wait_for('terminal-find-query')
        tool('type_text', target='.terminal-find-query', text='powershell')
        wait_for('42 / 42')
        tool('click', target='.toggle-theme')
        tool('wait_frames', frames=2)
        shot('workspace-terminal-find-wide.png')
        tool('click', target='.terminal-find-close')
        tool('click', target='.toggle-theme')
        tool('resize', width=820, height=590)

        search_rows('Legacy desktop')
        connection_action('Legacy desktop', 'tree-open')
        state = wait_for('无法打开连接')
        assert '当前版本尚未接入 VNC' in state
        tool('click', target='.acknowledge-connect-failure')
        connection_action('Legacy desktop')
        tool('click', target='.editor-name')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-name', text='SSH console')
        tool('click', target='.protocol-option[data-protocol="TERMINAL"]')
        enter('.editor-terminal-command', 'ssh legacy.example.test')
        assert 'advanced-options' not in read()
        editor_chrome(590)
        tool('click', target='.save-connection')
        assert exported_entry('SSH console')['Protocol'] == 'TERMINAL'
        search_rows('SSH console')
        connection_action('SSH console', 'tree-open')
        assert '终端已打开 · SSH console' in read()
        assert_tab_visible('终端 · SSH console')

        tool('resize', width=1180, height=940)
        search_rows('Build desktop')
        connection_action('Build desktop')
        tool('click', target='.advanced-options')
        option('高级选项', 'devices')
        option('驱动器重定向', 'selected')
        enter('.editor-drive-letters', '*')
        tool('click', target='.save-connection')
        assert '请输入要重定向的盘符' in read()
        tool('click', target='.editor-drive-letters')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-drive-letters', text='e:、d:')
        assert '请输入要重定向的盘符' not in read()
        shot('workspace-rdp-drive-selection-wide.png')
        tool('click', target='.save-connection')
        drive_profile = exported_entry('Build desktop')
        assert drive_profile['RedirectDriveLetters'] == 'D,E' and drive_profile['RedirectDrives'] is None

        search_rows('Build desktop')
        connection_action('Build desktop')
        tool('click', target='.advanced-options')
        option('高级选项', 'devices')
        assert 'editor-drive-letters' in read()
        tool('resize', width=820, height=590)
        tool('scroll', target='.editor-body', deltaY=-330)
        tool('wait_frames', frames=3)
        editor_chrome(590)
        shot('workspace-rdp-drive-selection-compact.png')
        option('驱动器重定向', 'off')
        assert 'editor-drive-letters' not in read()
        tool('click', target='.save-connection')
        drive_child = exported_entry('Build desktop')
        assert drive_child['RedirectDrives'] is False and 'RedirectDriveLetters' not in drive_child

        search_rows('Protected folder')
        connection_action('Protected folder', 'tree-delete')
        assert '确定删除「Protected folder」？' in read()
        tool('click', target='.confirm-delete')
        assert '请先移走目录中的连接或子目录' in read()
        tool('press_key', key='Escape')
        assert 'confirm-delete' not in read() and row_control('Protected folder', 'tree-select')

        search_rows('SSH console')
        connection_action('SSH console', 'tree-delete')
        wait_for('确定删除「SSH console」？')
        shot('workspace-sidebar-delete-compact.png')
        tool('click', target='.cancel-delete')
        assert row_control('SSH console', 'tree-select')
        connection_action('SSH console', 'tree-delete')
        tool('click', target='.confirm-delete')
        wait_for('没有匹配的连接')
        assert '终端 · SSH console' in tab_names()

        search_rows('Windows 工作站')
        connection_action('Windows 工作站')
        scroll_dialog_end()
        assert 'custom-icon' not in read()
        tool('click', target='.icon-picker-trigger')
        presets = json.loads(tool('get_tree', target='.icon-presets')['content'][0]['text'])['nodes']
        buttons = [node for node in presets if 'icon-preset' in node.get('classes', '').split()]
        assert len(buttons) == 20 and len({round(button['y']) for button in buttons}) == 4
        shot('workspace-icon-presets-compact.png')
        tool('click', target='.icon-preset[data-icon="database"]')
        tool('wait_frames', frames=4)
        tool('click', target='.save-connection')
        assert exported_entry('Windows 工作站')['Icon'] == 'database'
        tool('resize', width=1180, height=940)
        tool('click', target='.toggle-theme')
        connection_action('Windows 工作站')
        scroll_dialog_end()
        tool('click', target='.icon-picker-trigger')
        shot('workspace-icon-presets-wide.png')
        tool('press_key', key='Escape')
        tool('wait_frames', frames=4)
        state = read()
        assert 'icon-presets' not in state and 'cancel-dialog' in state, (
            'icon-presets' in state, 'cancel-dialog' in state)
        tool('click', target='.cancel-dialog')
        tool('click', target='.toggle-theme')
        tool('resize', width=820, height=590)

        custom_svg = b'<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24"><circle cx="12" cy="12" r="10" fill="#ec619b"/></svg>'
        icon_file = profile / 'fixture-icon.svg'
        icon_file.write_bytes(custom_svg)
        connection_action('Windows 工作站')
        scroll_dialog_end()
        tool('click', target='.icon-picker-trigger')
        tool('click', target='.icon-preset[data-icon="custom"]')
        tool('wait_frames', frames=4)
        wait_for('custom-icon')
        shot('workspace-icon-custom-field.png')
        enter('.custom-icon', str(icon_file))
        tool('click', target='.save-connection')
        wait_for('tree-custom-icon')
        assert exported_entry('Windows 工作站')['Icon'] == str(icon_file)
        shot('workspace-icon-local-compact.png')

        loaded = threading.Event()

        class IconHandler(BaseHTTPRequestHandler):
            def do_GET(self):
                assert self.path == '/fixture-icon.svg'
                self.send_response(200)
                self.send_header('Content-Type', 'image/svg+xml')
                self.send_header('Content-Length', str(len(custom_svg)))
                self.end_headers()
                self.wfile.write(custom_svg)
                loaded.set()

            def log_message(self, format, *args):
                pass

        with ThreadingHTTPServer(('127.0.0.1', 0), IconHandler) as server:
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                icon_url = f'http://127.0.0.1:{server.server_port}/fixture-icon.svg'
                connection_action('Windows 工作站')
                scroll_dialog_end()
                tool('click', target='.custom-icon')
                tool('press_key', key='Ctrl+A')
                tool('type_text', target='.custom-icon', text=icon_url)
                tool('click', target='.save-connection')
                assert exported_entry('Windows 工作站')['Icon'] == icon_url
                tool('wait_frames', frames=4)
                assert loaded.wait(6), 'The saved HTTP icon was not requested'
                tool('wait_frames', frames=4)
                shot('workspace-icon-http-compact.png')
            finally:
                server.shutdown()

        connection_action('Windows 工作站')
        advanced('connection')
        tool('resize', width=1180, height=940)
        tool('click', target='.remember-gateway-password')
        enter('.editor-gateway-password', 'Synthetic gateway password')
        tool('click', target='.save-connection')
        tool('resize', width=820, height=590)

        plain_backup = profile / 'connections-with-passwords.json'
        tool('click', target='.export-connections')
        enter('.connection-file-path', str(plain_backup))
        tool('click', target='.export-passwords')
        shot('workspace-export-consent-compact.png')
        tool('click', target='.confirm-file-action')
        wait_for('已导出连接及明文密码')
        try:
            backup = json.loads(plain_backup.read_text(encoding='utf-8'))
            assert backup['Format'] == 'ModernRemote.PlaintextBackup.v1'
            passwords = {item['EntryId']: item for item in backup['Passwords']}
            entries = {entry['Name']: entry for entry in backup['Data']['Entries']}
            assert passwords[entries['Windows 工作站']['Id']]['GatewayPassword'] == 'Synthetic gateway password'
            assert passwords[entries['Migrated; server']['Id']]['Password'] == 'fixture-only'
            assert entries['Windows 工作站']['Icon'] == icon_url and not entries['Windows 工作站'].get('LoadCustomIcon')
            assert all(entry['Credential'] is None and entry['GatewayCredential'] is None for entry in entries.values())
            tool('click', target='.import-connections')
            tool('click', target='.import-source-option[data-source="modernremote"]')
            enter('.connection-file-path', str(plain_backup))
            tool('click', target='.confirm-file-action')
            assert '已迁移' in wait_for('已迁移')
            assert 'Synthetic workspace password' not in read()
        finally:
            plain_backup.unlink(missing_ok=True)
        if 'close-import-result' in read():
            tool('click', target='.close-import-result')
        tool('click', target='.workspace-settings')
        wait_for('软件更新')
        tool('click', target='.auto-check-updates')
        assert '☐ 启动时自动检查更新' in read()
        tool('click', target='.auto-check-updates')
        assert '☑ 启动时自动检查更新' in read()
        tool('click', target='.check-update')
        wait_for('可更新到 v0.1.0')
        tool('click', target='.download-update')
        wait_for('安装包已通过校验')
        shot('workspace-updates-compact.png')
        tool('click', target='.close-settings')
        tool('resize', width=1180, height=760)
        tool('click', target='.toggle-theme')
        tool('click', target='.workspace-settings')
        shot('workspace-updates-wide.png')
        tool('click', target='.close-settings')
        assert 'update-available' in read()
        terminal_settings = profile / 'settings.json'
        terminal_settings.write_text(r'''{
          // A portable fixture with comments, a BOM, and trailing commas.
          "profiles": {
            "defaults": { "startingDirectory": "%USERPROFILE%" },
            "list": [
              { "name": "Fixture Terminal SSH", "commandline": "ssh alice@fixture.example.test" },
              { "name": "Fixture Terminal CMD", "guid": "{0caa0dad-35be-5f56-a8ff-afceeeaa6101}", "startingDirectory": null },
              { "name": "Fixture Hidden", "hidden": true, "commandline": "cmd.exe" },
              { "name": "Fixture Admin", "elevate": true, "commandline": "cmd.exe" },
              { "name": "Fixture Dynamic", "source": "Test.Dynamic" },
              { "name": "Fixture Incompatible", "commandline": "cmd.exe", "startingDirectory": "relative" },
            ],
          },
        }''', encoding='utf-8-sig')
        tool('click', target='.import-connections')
        state = wait_for('import-source-option')
        assert all(source in state for source in ('mRemoteNG', 'Windows Terminal', 'ModernRemote'))
        shot('workspace-import-sources-wide.png')
        tool('resize', width=700, height=520)
        tool('click', target='.import-source-option[data-source="terminal"]')
        nodes = json.loads(tool('get_accessibility_tree')['content'][0]['text'])['a11yNodes']
        assert any(node.get('name') == '选择 Windows Terminal 的 settings.json' for node in nodes)
        shot('workspace-import-sources-compact.png')
        enter('.connection-file-path', str(invalid_json))
        tool('click', target='.confirm-file-action')
        assert 'workspace-dialog' in read() and 'close-import-result' not in read()
        tool('click', target='.cancel-dialog')
        tool('click', target='.import-connections')
        tool('click', target='.import-source-option[data-source="terminal"]')
        enter('.connection-file-path', str(terminal_settings))
        tool('click', target='.confirm-file-action')
        result = wait_for('导入 2 个终端配置')
        for notice in ('跳过隐藏的配置', 'Fixture Admin', 'Fixture Dynamic', 'Fixture Incompatible'):
            assert notice in result, notice
        shot('workspace-terminal-import-result-compact.png')
        tool('click', target='.close-import-result')
        imported = {entry['Name']: entry for entry in exported_entries()}
        folder = imported['Windows Terminal']
        ssh = imported['Fixture Terminal SSH']
        cmd = imported['Fixture Terminal CMD']
        assert folder['Folder'] and folder['Parent'] is None
        assert ssh['Parent'] == cmd['Parent'] == folder['Id']
        assert ssh['Protocol'] == cmd['Protocol'] == 'TERMINAL'
        assert ssh['TerminalCommand'] == 'ssh alice@fixture.example.test' and cmd['TerminalCommand'] == 'cmd.exe'
        assert ssh['TerminalWorkingDirectory'] == os.environ['USERPROFILE']
        assert cmd.get('TerminalWorkingDirectory') is None
        assert ssh['TerminalReview'] == cmd['TerminalReview'] == 'Imported'
        assert not any(name in imported for name in ('Fixture Hidden', 'Fixture Admin', 'Fixture Dynamic', 'Fixture Incompatible'))
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.connection-search', text='Fixture Terminal SSH')
        before_tabs = tab_names()
        connection_action('Fixture Terminal SSH', 'tree-open')
        assert '首次启动终端' in read() and tab_names() == before_tabs
        tool('click', target='.cancel-dialog')
        connection_action('Fixture Terminal SSH', 'tree-open')
        assert '下次将直接打开这条连接' in read()
        tool('click', target='.save-connection')
        connection_action('Fixture Terminal SSH', 'tree-open')
        assert '终端 · Fixture Terminal SSH' in tab_names()
        assert not exported_entry('Fixture Terminal SSH').get('TerminalReview')
        connection_action('Fixture Terminal SSH', 'tree-select')
        tool('press_key', key='F2')
        wait_for('tree-rename-input')
        tool('type_text', target='.tree-rename-input', text='Fixture Terminal SSH renamed')
        tool('press_key', key='Enter')
        tagged = 'Fixture Terminal SSH renamed'
        assert exported_entry(tagged)['Protocol'] == 'TERMINAL'
        assert badges(row_control(tagged, 'tree-select')) == ['SSH']
        tool('click', target=row_control(tagged, 'tree-menu-trigger'))
        wait_for('tree-open')
        assert '启动时自动打开' not in read()
        tool('press_key', key='Escape')
        connection_action(tagged)
        scroll_dialog_end()
        tool('click', target='.rdp-toggle[aria-label="启动时自动打开"]')
        tool('click', target='.save-connection')
        assert exported_entry(tagged)['OpenOnStartup'] is True
        assert badges(row_control(tagged, 'tree-select')) == ['SSH', '自启']
        tool('hover', target='.startup-badge')
        wait_for('startup-tooltip')
        tooltip = json.loads(tool('get_tree', target='.startup-tooltip')['content'][0]['text'])['nodes']
        assert any(node.get('text') == '启动时自动打开' for node in tooltip), tooltip
        shot('workspace-open-on-startup-compact.png')
        tool('resize', width=1180, height=760)
        tool('hover', target='.startup-badge')
        wait_for('startup-tooltip')
        shot('workspace-open-on-startup-wide.png')

        search_rows('Fixture Terminal CMD')
        assert badges(row_control('Fixture Terminal CMD', 'tree-select')) == []
        search_rows(tagged)
        connection_action(tagged)
        scroll_dialog_end()

        def tag_action(selector, label, color):
            tool('click', target=selector)
            tool('wait_frames', frames=4)
            scroll_dialog_end()
            tool('click', target='.connection-tag-name')
            tool('press_key', key='Ctrl+A')
            tool('type_text', target='.connection-tag-name', text=label)
            tool('click', target=f'.connection-tag-color[data-tone="{color}"]')
            shot('workspace-connection-tag-editor.png')
            tool('click', target='.save-connection-tag')
            tool('wait_frames', frames=4)

        tag_action('.add-connection-tag', '生产环境', 'red')
        tag_action('.add-connection-tag', '夜间维护', 'violet')
        tool('click', target='.save-connection')
        assert exported_entry(tagged)['Tags'] == [
            {'Name': '生产环境', 'Color': 'red'}, {'Name': '夜间维护', 'Color': 'violet'}]
        assert badges(row_control(tagged, 'tree-select')) == ['SSH', '自启', '生产环境', '+1']
        tool('hover', target='.connection-tree .manual-badge')
        wait_for('manual-tags-tooltip')
        tooltip = json.loads(tool('get_tree', target='.manual-tags-tooltip')['content'][0]['text'])['nodes']
        assert any(node.get('text') == '生产环境、夜间维护' for node in tooltip), tooltip
        rows = search_rows('夜间维护')
        assert tagged in rows and 'Fixture Terminal CMD' not in rows
        session = next(node for node in json.loads(read())['nodes']
                       if node.get('text') == 'Fixture Terminal SSH' and 'session-tab-label' in node.get('classes', '').split())
        assert badges(session['parent']) == ['SSH', '生产环境', '+1']
        tool('click', target='.toggle-theme')
        shot('workspace-connection-tags-wide.png')
        tool('resize', width=820, height=590)
        tool('click', target='.toggle-theme')
        shot('workspace-connection-tags-compact.png')
        connection_action(tagged)
        scroll_dialog_end()
        tag_action('.edit-connection-tag[data-tone="red"]', '测试环境', 'green')
        tool('click', target='.edit-connection-tag[data-tone="violet"]')
        scroll_dialog_end()
        tool('click', target='.remove-connection-tag')
        scroll_dialog_end()
        tool('click', target='.rdp-toggle[aria-label="启动时自动打开"]')
        tool('click', target='.save-connection')
        rows = search_rows('测试环境')
        assert tagged in rows and badges(row_control(tagged, 'tree-select')) == ['SSH', '测试环境']
        saved = exported_entry(tagged)
        assert saved['Tags'] == [{'Name': '测试环境', 'Color': 'green'}]
        assert not saved.get('OpenOnStartup')
        logs = tool('get_console_logs')['content']
        (root / 'artifacts' / 'workspace-console-logs.json').write_text(json.dumps(logs, ensure_ascii=False), encoding='utf-8')
        print('PASS workspace, terminal themes and search, sidebar menu alignment, RDP login, imports, icons, startup settings, connection tags, and credential consent')
    finally:
        proc.stdin.close()
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()
