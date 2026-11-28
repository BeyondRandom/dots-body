# Dots Body

Dots Body lets an agent use Windows applications through the same screen, keyboard, and mouse controls a person uses. The agent can inspect a desktop capture, run a sequence of actions, and review the resulting image against a pinned reference. That makes it possible to work with applications such as Microsoft Paint or older CAD software through their existing interfaces. The optional Dots Net companion gives the agent structured access to page controls in a Chromium browser. A separate read-only Director view lets an orchestrating agent check progress while the worker continues.

The paper calls the learning loop **Recursive Workflow Improvement (RWI)**. A person or supervising agent spots a recurring operation, the worker saves and tests it as a tagged recipe, and a later worker can find, reuse, or revise it. The procedures improve while the model weights stay fixed. The experiments trace that process from early Paint studies and travel badges to timed Luna and Terra portraits. In the final Terra hour, a human correction became a tagged brush-fill recipe in 85 seconds, and three invocations exposed where it still needed work.

**[Read the full paper: Recursive Workflow Improvement — Digital Apprenticeship for Desktop Agents](https://www.hexagonflux.com/blog/rwi)**

[Download for Windows](https://github.com/BeyondRandom/dots-body/releases/latest) · [Experiment gallery](gallery/README.md) · [Changelog](projects/dots-screen/CHANGELOG.md)

## What the agents made

| Starry Night in Microsoft Paint | Final Terra Pearl Girl study |
| --- | --- |
| [![The finished Starry Night study in Paint](gallery/figures/11-starry-night-title-16x9.png)](gallery/figures/06-starry-night-progression.png) | [![Terra's final Girl with a Pearl Earring study in Paint](gallery/figures/12-vermeer-final-gallery-16x9.png)](gallery/figures/04-vermeer-terra-comparison.png) |

[![Four views of the mounting plate built by Luna in Autodesk Inventor 2015](gallery/figures/14-inventor-finished-part-four-views.png)](gallery/cad/README.md)

[Explore the Inventor stages and download the CAD files](gallery/cad/README.md)

### When the agent is using your computer

![Dots is using your computer banner, orange edge glow, and active cursor on a plain test background](gallery/figures/15-dots-body-hands-activity-overlay.png)

The Hands activity indicator uses a soft orange border and a top banner. This is the app’s overlay rendered on a test background. Press **Esc** to cancel active input.

## Install on Windows

1. Download **DotsBody-Setup.exe** from [Releases](https://github.com/BeyondRandom/dots-body/releases/latest). Run it as the Windows user who runs Codex. Setup installs per user on 64-bit Windows.
2. Keep the Codex MCP and skill options selected if you use Codex. Setup can also add a desktop shortcut or start screen capture at sign-in. Both are optional.
3. Open **Dots Body** from Start. Add **DotsNet-Setup.exe** from the same release if you want to use the Browser tab. Dots Body opens the companion on demand.

The release includes SHA-256 checksums. The setup executables are unsigned, so Windows may display a publisher warning. Compare the download with the release checksum before running it.

### Unattended installation

Clone the repository and run this in PowerShell on the target Windows PC, under the user who will run Codex:

~~~powershell
git clone https://github.com/BeyondRandom/dots-body.git
Set-Location dots-body
.\install-windows.ps1 -Version v0.45.15
~~~

The script downloads the selected release, checks each requested installer against its SHA-256 manifest, and runs setup silently. Omit `-Version` for the latest release. Add `-IncludeBrowser` for Dots Net, `-SkipCodexRegistration` to install only the application, or `-StartAtSignIn` to opt into sign-in capture. For an offline install, download the installer files and `SHA256SUMS.txt` into one directory and pass `-InstallerDirectory` instead of `-Version`. Open Dots Body when you are ready to use it.

## Connect Codex

Open Dots Body and review **Settings > Allow agent access**. Focus and input have their own switches. After setup, refresh your MCP servers or restart Codex, then open a **new local chat on this Windows PC**. Try:

> Use Dots Body. Call screen_status and tell me whether Vision is running and Hands is armed. Then use body_recipes to find Microsoft Paint recipes for filling a closed region.

The installer registers the MCP endpoint and local skill separately. Check **Settings > MCP servers** in Codex if the tools are missing. Some client versions put MCPs under **Settings > Plugins**. On the CLI you can inspect or add the local STDIO server:

~~~powershell
$body = Join-Path $env:USERPROFILE 'Applications/DotsScreen'
codex mcp get dots-body --json
codex mcp add dots-body -- (Join-Path $body 'DotsScreen.Mcp.exe')
~~~

Run the `add` command if the entry is missing. For a custom install directory, substitute its path. The server takes no arguments, and a local connection needs no API key or public network endpoint. [OpenAI MCP configuration guide](https://learn.chatgpt.com/docs/extend/mcp?surface=cli)

### Troubleshoot

| Symptom | What to check |
| --- | --- |
| Codex cannot find the tools | Restart or refresh Codex and start a new local chat. Check `connector-status.json` beside the executable. If Codex was installed after Dots Body, rerun setup or run `DotsScreen.SetupTools.exe register` from the app folder. |
| Tools work but the skill is missing | Check `plugin/plugin-status.json` in the app folder. Run `DotsScreen.SetupTools.exe plugin-register` to retry with the Codex CLI. If your connected Windows session does not discover the skill automatically, point it to `plugin/plugins/dots-body/skills/dots-body/SKILL.md`. |
| Vision has no current image | Start Vision from Dots Body. Verify agent access, the selected display, and an unlocked Windows desktop. |
| Hands will not act | Confirm the focus and input permissions and the current target window. Fetch a fresh frame before retrying. Use physical Escape, Ctrl+Alt+F12, or **Stop Hands** to cancel active desktop input. |
| Browser is unavailable | Install the optional Dots Net setup from the same release and open the Browser tab in Dots Body. |
| A hosted cloud chat cannot see the PC | Local STDIO belongs to the Windows machine that launched it. Use a supported connected Windows execution route with owner approval. |

## Build and test

Build on 64-bit Windows with the .NET Framework C# compiler, a Windows 10 or 11 SDK containing Windows.winmd, Node.js 24 with npm, and Inno Setup 7. The Dots Net build downloads the pinned Electron runtime and retains its upstream notices.

~~~powershell
.\scripts\build-release.ps1
.\projects\dots-screen\tests\check-chaining.ps1
npm --prefix projects/dots-net test
~~~

Installers and the checksum manifest land in `dist/`. Use `-BodyOnly` to build without the Electron browser, or `-InnoCompiler` to specify the Inno Setup compiler location.

[Desktop app source](projects/dots-screen) · [Browser source](projects/dots-net) · [Codex skill source](projects/dots-body-plugin)

## Experiment gallery

The [gallery](gallery/README.md) contains the saved Paint works and cropped progress figures from the Recursive Workflow Improvement experiments, including the Starry Night progression, the postcard and badge runs, and the Luna and Terra Vermeer comparisons. It also includes the [three Inventor stages](gallery/cad/README.md) as editable IPT files and portable STEP exports.
