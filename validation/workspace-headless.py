import base64
import json
import subprocess
from pathlib import Path

root = Path(__file__).resolve().parents[1]
(root / 'artifacts').mkdir(exist_ok=True)
with (root / 'artifacts/workspace-mcp-stderr.log').open('w', encoding='utf-8') as log:
    proc = subprocess.Popen(
        ['dotnet', 'tool', 'run', 'awaui', 'debug', 'mcp', '--project', str(root / 'src/ModernRemote.Windows/ModernRemote.Windows.csproj'), '--headless', '--no-watch', '--startup-timeout', '60000'],
        stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=log, text=True, encoding='utf-8', bufsize=1,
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

        def shot(name):
            image = next(item['data'] for item in tool('screenshot')['content'] if item['type'] == 'image')
            path = root / 'artifacts' / name
            path.write_bytes(base64.b64decode(image))
            assert path.read_bytes().startswith(b'\x89PNG\r\n\x1a\n')

        tree = read()
        assert '部署服务器' in tree and 'Windows 工作站' in tree and 'window-titlebar' in tree and 'command-bar' not in tree, tree[:1600]
        assert '临时连接' in json.dumps(json.loads(tool('get_accessibility_tree')['content'][0]['text']), ensure_ascii=False)
        shot('workspace-dark.png')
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
        tool('click', target='.tree-open')
        assert 'SSH · 部署服务器' in read()
        tool('click', target='.open-quick-connect')
        tool('click', target='.quick-protocol')
        tool('click', target='.quick-host')
        tool('type_text', target='.quick-host', text='temp.example.test:2200')
        tool('click', target='.quick-connect')
        assert 'SSH · temp.example.test' in read()
        tool('click', target='.toggle-theme')
        tool('resize', width=820, height=590)
        tool('wait_frames', frames=2)
        tool('hover', target='.window-maximize')
        style = json.loads(tool('get_computed_style', target='.window-maximize')['content'][0]['text'])['styles']
        assert style['background-color'] == 'rgb(220, 229, 238)'
        tool('hover', target='.window-close')
        style = json.loads(tool('get_computed_style', target='.window-close')['content'][0]['text'])['styles']
        assert style['background-color'] == 'rgb(196, 43, 28)' and style['color'] == 'rgb(255, 255, 255)'
        shot('workspace-light-compact.png')
        tool('click', target='.add-connection')
        tool('click', target='.editor-name')
        tool('type_text', target='.editor-name', text='新测试服务器')
        tool('click', target='.editor-host')
        tool('type_text', target='.editor-host', text='test.example.test')
        shot('workspace-editor-compact.png')
        tool('click', target='.save-connection')
        assert '已保存连接' in read()
        tool('click', target='.add-connection')
        tool('click', target='.cancel-dialog')
        csv = root / 'artifacts' / 'workspace-mremoteng-test.csv'
        csv.write_text('Name;Id;Parent;NodeType;Hostname;Protocol;Password\n'
                       'Migrated folder;folder;;Container;;;\n'
                       '"Migrated; server";server;folder;Connection;ssh.example.test;SSH2;fixture-only\n', encoding='utf-8')
        tool('click', target='.import-connections')
        tool('click', target='.connection-file-path')
        tool('type_text', target='.connection-file-path', text=str(csv))
        tool('click', target='.confirm-file-action')
        assert '导入 2 项' in read()
        tool('click', target='.connection-search')
        tool('press_key', key='Ctrl+A')
        tool('press_key', key='Backspace')
        tree = read()
        assert 'Migrated folder' in tree and 'Migrated; server' in tree and 'fixture-only' not in tree
        tool('resize', width=1100, height=860)

        def enter(selector, text):
            tool('click', target=selector)
            tool('type_text', target=selector, text=text)

        def edit_connection(name):
            nodes = json.loads(read())['nodes']
            by_ref = {node['ref']: node for node in nodes}
            text = next(node for node in nodes if node.get('text', '').endswith(name))
            row = text
            while 'tree-row' not in row.get('classes', '').split():
                row = by_ref[row['parent']]
            edit = next(node['ref'] for node in nodes if node.get('parent') == row['ref'] and 'tree-edit' in node.get('classes', '').split())
            tool('click', target=edit)

        tool('click', target='.add-folder')
        enter('.editor-name', '运维组')
        tool('click', target='.advanced-options')
        enter('.editor-user', 'relay')
        tool('click', target='.save-connection')
        enter('.connection-search', '部署')
        edit_connection('部署服务器')
        tool('click', target='.choose-parent')
        nodes = json.loads(read())['nodes']
        by_ref = {node['ref']: node for node in nodes}
        destination = next(node for node in nodes if node.get('text') == '运维组')
        while 'destination-folder' not in destination.get('classes', '').split():
            destination = by_ref[destination['parent']]
        tool('click', target=destination['ref'])
        tool('click', target='.editor-user-inherit')
        tree = read()
        assert '目录 · 运维组' in tree
        a11y = json.dumps(json.loads(tool('get_accessibility_tree')['content'][0]['text']), ensure_ascii=False)
        assert '运维组 · relay' in a11y
        tool('click', target='.save-connection')
        edit_connection('部署服务器')
        tool('click', target='.editor-user-inherit')
        tool('click', target='.editor-user')
        tool('press_key', key='Ctrl+A')
        tool('press_key', key='Backspace')
        tool('click', target='.save-connection')
        edit_connection('部署服务器')
        a11y = json.dumps(json.loads(tool('get_accessibility_tree')['content'][0]['text']), ensure_ascii=False)
        assert '留空以覆盖继承值' in a11y and '运维组 · relay' not in a11y
        shot('workspace-inheritance.png')

        tool('click', target='.editor-name')
        tool('press_key', key='Ctrl+A')
        tool('type_text', target='.editor-name', text='部署服务器 (更新)')
        tool('click', target='.save-connection')
        original = next(node['ref'] for node in json.loads(read())['nodes']
                        if node.get('text') == 'SSH · 部署服务器' and 'session-tab' in node.get('classes', '').split())
        tool('click', target=original)
        tool('click', target='.reconnect-session')
        assert 'SSH · 部署服务器 (更新)' in read()
        assert '2 个会话' in read() and 'SSH · temp.example.test' in read()

        tool('press_key', key='Ctrl+PageDown')
        assert 'temp.example.test:2200 · 已连接' in read()
        tool('press_key', key='Ctrl+PageUp')
        assert 'ssh.example.test:22 · 已连接' in read()
        tool('press_key', key='Ctrl+T')
        assert 'workspace-dialog' in read()
        tool('click', target='.quick-connect')
        assert '请输入主机名或地址' in read() and 'workspace-dialog' in read()
        tool('press_key', key='Escape')
        assert 'workspace-dialog' not in read()
        print('PASS title bar, a11y, search, SSH tabs, editor, theme, CSV, inheritance, reconnect and invalid connection')
    finally:
        proc.stdin.close()
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()
