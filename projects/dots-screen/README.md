# Dots Body on Windows

Open **Dots Body** from Start. Add the **Dots Net** companion to use the Browser
tab. Vision displays capture from your selected monitor. Hands exposes desktop
actions within the permissions in Settings. Automations contains the tagged
recipe library, and Activity records action and review evidence.

If you selected Codex registration, refresh MCP servers or restart Codex and
start a new local chat. Ask Codex to call `screen_status` and search Paint
recipes with `body_recipes`. For manual STDIO setup, run this in PowerShell
while signed in as the same Windows user:

```powershell
$body = Join-Path $env:USERPROFILE 'Applications/DotsScreen'
codex mcp add dots-body -- (Join-Path $body 'DotsScreen.Mcp.exe')
codex mcp get dots-body --json
```

If the connection is missing, see Settings > MCP servers in Codex. Some
versions put MCPs under Settings > Plugins. Check `connector-status.json`
beside the installed executable. For skill registration, check
`plugin/plugin-status.json` or run `DotsScreen.SetupTools.exe plugin-register`
from the app folder. A hosted cloud environment needs a connected Windows
execution route to use this local installation.

In Dots Body, review Settings > Allow agent access and the separate switches
for window focus and input. Opening the app starts Vision according to your
settings. Physical Escape, Ctrl+Alt+F12, or Stop Hands cancels desktop input.
See the repository README for installation and troubleshooting.
