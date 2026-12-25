# MCP registry and desktop bundle: 1.1.9 metadata

Status: DRAFT, NOT SUBMITTED. Nothing here has been published, installed from a bundle or validated by a registry. 1.1.9 isn't released; two values can only be filled in from the released file.

Sources checked 21 December 2026: the registry schema (https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json: name pattern, description at most 100 characters, SHA-256 required for an mcpb package) and the bundle manifest guide (https://github.com/modelcontextprotocol/mcpb/blob/main/MANIFEST.md, manifest version 0.3). Read both again before submitting.

## server.json

```json
{
  "$schema": "https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json",
  "name": "io.github.adeeb111/adeebometer",
  "title": "AdeeboMeter",
  "description": "Ask a Windows PC about its network and health, live and past, with evidence you can check.",
  "version": "1.1.9",
  "websiteUrl": "https://adeebometer.com/agents.html",
  "repository": { "url": "https://github.com/adeeb111/AdeeboMeter", "source": "github" },
  "packages": [
    {
      "registryType": "mcpb",
      "identifier": "https://github.com/adeeb111/AdeeboMeter/releases/download/v1.1.9/AdeeboMeter-1.1.9.mcpb",
      "version": "1.1.9",
      "fileSha256": "FILL IN: lower-case SHA-256 of the released .mcpb",
      "transport": { "type": "stdio" }
    }
  ]
}
```

## manifest.json, inside AdeeboMeter-1.1.9.mcpb (a zip with this file and server/AdeeboMeter.exe)

```json
{
  "manifest_version": "0.3",
  "name": "adeebometer",
  "display_name": "AdeeboMeter",
  "version": "1.1.9",
  "description": "Ask a Windows PC about its network and health, live and past, with evidence you can check.",
  "long_description": "AdeeboMeter has to be installed and running, with Settings > General > AI assistants turned on by you. This connects an assistant to it. Reading is the default; running checks and three small changes are separate levels.",
  "author": { "name": "Adeeb Khan", "url": "https://adeebometer.com" },
  "homepage": "https://adeebometer.com/agents.html",
  "license": "GPL-3.0",
  "server": {
    "type": "binary",
    "entry_point": "server/AdeeboMeter.exe",
    "mcp_config": { "command": "${__dirname}/server/AdeeboMeter.exe", "args": ["--mcp"] }
  },
  "compatibility": { "platforms": ["win32"] },
  "tools_generated": true
}
```

The bundle carries only the connecting helper: it measures nothing itself and asks the running app, so a bundle without the app answers `not_running`.

## Owner steps

1. Release 1.1.9.
2. Build the .mcpb from the signed release exe, add it to the release, and put its SHA-256 in server.json.
3. Install the bundle in one client on a test PC. Try it with the app closed, with assistants off, and at Look.
4. Publish agents.html first, so websiteUrl works.
5. Sign in to the registry's publisher tool as adeeb111 (that proves the io.github.adeeb111 name) and publish server.json.
6. Other directories: use the same name, description and link. Say that you are the author, that a person has to turn access on, and that the benefit to agents is unmeasured.

## WinGet

winget-readiness-2026-12-01.md still holds: there is no unattended install, so no EXE manifest is ready. Fields for one, once a silent route exists and is tested: PackageIdentifier AdeebKhan.AdeeboMeter, PackageName AdeeboMeter, Publisher Adeeb Khan, License GPL-3.0, PackageUrl https://adeebometer.com, ShortDescription "Free, local-first Windows network monitor and troubleshooter", Tags network, monitoring, diagnostics, mcp.
