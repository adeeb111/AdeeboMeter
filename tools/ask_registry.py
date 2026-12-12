#!/usr/bin/env python3
"""AdeeboAsk pilot: AdeeboMeter's registry (pages, checks, assistant calls, personas, moods) read from the C# sources,
in the shape AskWindow.Registry() sends the page. For running the pilot in Node (tools/ask_pilot.mjs) away from Windows.
Usage: python3 tools/ask_registry.py > /tmp/ask-registry.json"""
import json, re, sys, os

root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
def src(p): return open(os.path.join(root, p), encoding='utf-8-sig').read()

fv, tb, mcp, ln = src('src/Ui/FullView.cs'), src('src/Ui/FullView.Toolbox.cs'), src('src/Mcp.cs'), src('src/Lines.cs')
m = re.search(r'tabNames = new Dictionary<string, string\[\]> \{(.*?)\n\s*\};', fv, re.S)
pages = [{'id': a, 'names': [b, c]} for a, b, c in re.findall(r'\{ "([\w-]+)", new\[\] \{ "([^"]*)", "([^"]*)" \} \}', m.group(1))]
checks = [{'id': a, 'group': g.capitalize(), 'title': t} for a, g, t in re.findall(r'\bT\("([\w-]+)", "([^"]+)", "([^"]+)"', tb)]
m = re.search(r'Tools = \{(.*?)\n\s*\};', mcp, re.S)
calls = [{'name': a, 'what': b, 'level': int(d)} for a, b, c, d in re.findall(r'new\[\] \{ "(\w+)", "((?:[^"\\]|\\.)*)", "(\w*)", "(\d)" \}', m.group(1))]
m = re.search(r'Personas = \{(.*?)\};', ln, re.S)
personas = [{'id': a, 'name': b} for a, b in re.findall(r'new\[\] \{ "([\w-]+)", "([^"]+)" \}', m.group(1))]
ids = re.search(r'Moods = \{([^}]*)\}', ln).group(1); names = re.search(r'MoodNames = \{([^}]*)\}', ln).group(1)
moods = [{'id': a, 'name': b} for a, b in zip(re.findall(r'"([^"]+)"', ids), re.findall(r'"([^"]+)"', names))]
json.dump({'about': 'AdeeboAsk: the chat inside AdeeboMeter. It reads your network and PC numbers and runs AdeeboMeter\'s checks when you say so.',
           'help': 'Ask what\'s wrong (slow internet, Wi-Fi drops, a slow PC, game lag, call quality), ask what a page or check does, or say "run a speed test". I only understand English.',
           'pages': pages, 'checks': checks, 'calls': calls, 'personas': personas, 'moods': moods}, sys.stdout, indent=1)
