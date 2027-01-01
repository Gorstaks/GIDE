# GIDE 1.1.4

GIDE runs a coding assistant on your Windows PC with [llama.cpp](https://github.com/ggml-org/llama.cpp) and a local model. It can write into the project folder you select.

**Commit or back up your work before you let it edit files.** Generated changes can remove working code, introduce errors or run unwanted commands. Inspect the diff and run your tests before accepting changes.

Model inference happens locally. The initial runtime and model downloads require network access, and any tools you run have their own permissions. Model size, available memory and GPU support determine speed.

[Installation](#installation) · [First launch](#first-launch) · [Tool reference](#tool-reference) · [Data and privacy](#data--privacy)

## Editor

Open a folder with Ctrl+K and double-click a file in Explorer. Ctrl+B toggles Explorer and Ctrl+J toggles chat. Drag the divider to resize chat.

| Shortcut | Action |
| --- | --- |
| Ctrl+N / Ctrl+O | Create or open a file |
| Ctrl+S / Ctrl+Shift+S | Save or save as |
| Ctrl+W | Close the current tab |
| Ctrl+F / F3 | Find text or jump to the next match |
| Ctrl+L | Add the selection or current document to the chat draft, up to 12,000 characters |
| Ctrl+Shift+R | Reload the current file from disk |
| Ctrl+P / Ctrl+Shift+F | Find files by name or search text on disk |
| Ctrl+Space | Request language server completions or suggest identifiers from open tabs |
| F12 / Ctrl+Shift+I | Go to definition or inspect a symbol |
| Ctrl+Shift+M | Read compiler diagnostics |
| F9 / F5 | Toggle breakpoint or launch and continue |
| F10 / F11 / Shift+F11 | Step over, into or out of a method |
| Ctrl+Alt+P / Shift+F5 | Pause or stop debugging |
| Ctrl+Alt+Space | Preview a local AI insertion at the cursor or replace the selection |
| Ctrl+backtick | Open the integrated PowerShell pane |
| Ctrl+Shift+G | Open Git status, diffs, staging, commits and recent history |

The editor supports UTF-8 text up to 2 MiB. Saving normalizes mixed line endings. Syntax colors use patterns for common programming languages. Search lists up to 200 hits. The editor checks for disk changes before overwriting a file.

**Agent mode** allows up to six model calls per request. Uncheck Agent for one response. The assistant can read project files and list directories. File operations require individual review. Rejecting a change stops the loop and keeps earlier approved edits. Save open edits first. Clean tabs refresh after approved changes. Agent files are limited to 256 KiB and reads return the first 8,000 characters. Stop takes effect after the current model call. AI completion changes the editor buffer only.

**Terminal and Git** use your local Windows account. The interactive terminal uses Windows ConPTY, WebView2 and locally bundled xterm.js. Drag the divider to resize it. Hide keeps the shell alive. Restart closes the shell and starts a fresh session. On machines without the required runtime the pane falls back to line mode. Git requires Git for Windows on PATH. Stage all covers the project folder and excludes the root chat history. Review Staged before committing. A commit includes everything staged in the repository, including changes staged outside GIDE.

## Code intelligence and debugging

Use only trusted projects, build scripts, servers and debug targets. Opening a project in a language server can run project-specific build logic.

1. Install a compatible .NET SDK. The full integration suite was verified on Windows x64 with .NET 11. Run `.\setup-tools.ps1` from the source directory or installed application directory to provision csharp-ls, NetCoreDbg and dotnet-coverage. The script downloads tools into `dist\tools` for source builds or `%LOCALAPPDATA%\GIDE\tools` for installed copies.
2. Open a trusted project, open a saved source file and select **Code > Start language server**. The setup script provides C# (csharp-ls), Python (Pyright), JavaScript and TypeScript (typescript-language-server), including JSX and TSX. A private Node runtime is included in the tool setup. GIDE sends open buffers of the active extension and subsequent changes to the local server. Restart the server to change extensions.
3. Build your application in the terminal with `dotnet build -c Debug`. Click the editor gutter to set a breakpoint. Press F5 and choose the built .NET DLL with its matching portable PDB. The debugger uses the last build on disk. Save and rebuild after edits.
4. The Debug pane shows the stack, locals and program output. Enter an expression in the bottom field while paused to evaluate it. Evaluations can run code. A program launched with no breakpoints stops at entry. Debug targets use the adapter's internal console, separate from the interactive terminal.

For another stdio language server, set `GIDE_LSP_<EXT>` to an absolute executable path before launching GIDE. For example, use `GIDE_LSP_PY`, `GIDE_LSP_PY_ID=python` and optionally `GIDE_LSP_PY_ARGS`. The client uses full-text sync, standard completion items and push diagnostics. Other servers and adapters may need additional capabilities. `GIDE_DAP` and `GIDE_DAP_ARGS` override the default CoreCLR adapter and its startup arguments.

## Testing

Run `test.cmd` from the repository root on Windows with .NET Framework 4.8, Windows PowerShell and Git installed. It builds a separate test executable in `dist` and returns a nonzero exit code on failure. The tests use temporary files, a disposable Git repository, a real PowerShell process and scripted model replies. Set `GIDE_PREVIEW=1` for an extra offscreen layout check.

The first build runs `terminal-deps.ps1` to fetch and verify pinned WebView2 and xterm.js packages. Keep the adjacent DLL, CSS and JS files with the executable. Install Microsoft Edge WebView2 Runtime for the embedded terminal. After provisioning the developer tools, `test.cmd full` adds real LSP, DAP and interactive terminal checks. The sample project targets net11.0 unless you set `GIDE_TEST_TFM`. Run `.\coverage.ps1` for the full suite with instrumentation. It writes Cobertura XML and a method-by-method CSV with missed line numbers under `dist`. Counts include compiler-generated methods and exclude test sources.

For manual verification, download a model, request an insertion with Ctrl+Alt+Space, review it and undo it. Ask Agent to read and patch a sample file. Reject once and verify the file is unchanged, then approve and inspect the Git diff. Model downloads, real inference, interactive dialogs, installer behavior and hardware acceleration require separate verification.

## Features

- **Local inference** runs on your PC. Setup downloads dependencies and models. Review network access before opening sensitive projects.
- **Auto-downloads llama.cpp** - requests the latest release from GitHub automatically.
- **GPU acceleration** - CUDA (NVIDIA), Vulkan (AMD/Intel), or CPU-only - detected and configured automatically.
- **Qwen3 model support** - choose from 4B, 8B, 14B, or 30B A3B models depending on your hardware.
- **Hardware-aware** - detects RAM, CPU cores, and GPU (NVIDIA/AMD/Intel) to pick the optimal model and backend.
- **Smart GPU offloading** - calculates optimal layer count based on VRAM vs model size for partial offload.
- **Auto port selection** - finds a free port automatically, no manual configuration needed.
- **Writes code directly** - model outputs are parsed and executed as file writes, not just displayed.
- **Confirmation before writing** - shows exactly what files will be created/modified/deleted before applying.
- **Partial edits (PATCH)** - small changes don't require rewriting entire files, saving tokens and time.
- **Auto-nudge** - if the model shows code without writing it, GIDE automatically asks it to write to disk.
- **Project-aware** - reads all source and documentation files in your project for full context.
- **Conversation memory** - full chat history is sent to the model and persisted to disk.
- **Bottom-docked prompt** - input stays at the bottom, giving AI responses maximum vertical space.
- **Chrome-dark theme** - clean dark UI with Mica backdrop (Win11) and region-clipped rounded buttons.
- **Project browser** - open a folder and GIDE will scan and provide context about your codebase.
- **Context menu integration** - right-click any folder in Explorer and choose "Run GIDE here".
- **Self-healing dependencies** - auto-detects and installs missing VC++ Redistributable at runtime.
- **Live status feedback** - status bar shows real-time progress during engine downloads and model loading.

---

## Requirements

- Windows 10 or later (64-bit)
- [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) (pre-installed on Windows 10/11)
- Free disk space for models:
  - Qwen3 4B: ~2.5 GB
  - Qwen3 8B: ~5 GB
  - Qwen3 14B: ~9 GB *(recommended)*
  - Qwen3 30B A3B: ~18.6 GB
- RAM: 4 GB minimum, 16 GB recommended for 14B model
- Internet connection on first launch (to download llama.cpp and chosen model)

---

## Installation

### Option A - Installer (recommended)
Download the latest `GIDE-Setup-*.exe` from the [releases page](https://github.com/Gorstaks/GIDE/releases) and run it.

The installer:
- Installs GIDE to `Program Files\GIDE`
- Downloads and installs the Visual C++ Redistributable if missing (required by llama.cpp)
- Adds "Run GIDE here" to the folder right-click context menu
- Creates Start Menu and optional desktop shortcuts

### Option B - Package manager

Choose one installation method in PowerShell. Add the Gorstaks bucket once per Windows account, then run the install command.

**WinGet**

```powershell
winget install --id Gorstaks.GIDE --exact --source winget
```

**Scoop**

```powershell
scoop bucket add gorstaks https://github.com/Gorstaks/scoop-bucket
scoop install gorstaks/gide
```

Use the same manager for updates.

- `winget upgrade --id Gorstaks.GIDE --exact --source winget`
- `scoop update gorstaks/gide`

Scoop unpacks the program without running setup, so the folder right-click entry is not added.

### Option C - Build from source
```
git clone https://github.com/Gorstaks/GIDE
cd GIDE
build.cmd
```
The compiled binary lands at `dist\GIDE.exe`.

Requires the .NET Framework 4.8 SDK / `csc.exe` (included with Visual Studio or the [.NET 4.8 Developer Pack](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48)).

---

## First Launch

On first launch GIDE will automatically:
1. Detect your GPU (NVIDIA -> CUDA, AMD/Intel -> Vulkan, none -> CPU)
2. Download the matching llama.cpp build from GitHub (~30-400 MB depending on backend)
3. Check and install the Visual C++ Redistributable if missing
4. Prompt you to select and download a Qwen3 model
5. Start the local inference server and begin responding

Progress is shown in the status bar throughout. Later launches can reuse downloaded files.

---

## Model Selection

Use the dropdown in the top-right corner to select a model. The recommended model for your hardware is pre-selected.

| Model | Size | RAM Required |
|---|---|---|
| Qwen3 4B | ~2.5 GB | 4 GB |
| Qwen3 8B | ~5 GB | 8 GB |
| Qwen3 14B *(recommended)* | ~9 GB | 16 GB |
| Qwen3 30B A3B | ~18.6 GB | 32 GB / 12 GB VRAM |

Click **Download** to download a model. Progress is shown in the status bar.

---

## How it works

1. GIDE starts a local `llama-server` process (llama.cpp) with your selected model.
2. Your messages are sent to the local server via the OpenAI-compatible `/v1/chat/completions` API.
3. The model generates a response locally (timeout: 30 minutes for large contexts).
4. The desktop app parses explicit tool markers. Plain Markdown remains in chat.
5. Agent mode returns tool results to the model for the next step.
6. A review window shows proposed file changes for approval or rejection.
7. Approved writes and patches use a temporary file followed by replacement or rename.
8. Qwen3 `<think>` blocks are automatically stripped from the output.

---

## Tool Reference

| Tool | Purpose | Format |
|------|---------|--------|
| `WRITE` | Create new file or overwrite existing | Path + full content |
| `PATCH` | Edit part of an existing file | Path + OLD text + NEW text |
| `READ` | View file contents | Path |
| `DELETE` | Remove a file or directory | Path |
| `RENAME` | Move or rename a file | Old path + new path |
| `RUN` | Disabled in the desktop agent. Use Terminal to run your own commands. | Console mode only |
| `LIST` | List directory contents | Path |

The model chooses the right tool automatically. PATCH is used for small edits (saves tokens), WRITE for new files or major rewrites.

---

## Project Context

When you open a folder, GIDE automatically:
- Scans all files recursively (skipping `bin`, `obj`, `node_modules`, `.git`, etc.)
- Reads source and documentation files (blacklist-based: skips binaries, media, archives)
- Includes file contents in the system prompt so the model understands your codebase
- Sends conversation history for multi-turn context

---

## Data & Privacy

- All inference runs locally on your hardware.
- No telemetry, no analytics, no remote logging.
- Models are stored in `%USERPROFILE%\.gide\models\`.
- llama.cpp binaries are stored in `%USERPROFILE%\.gide\bin\`.
- Chat history is saved to `.gide_history.json` in the project folder.

---

## Building the installer

Requires [Inno Setup 6 or 7](https://jrsoftware.org/isinfo.php).

```
build.cmd
```

Output: `releases\1.0.0\GIDE-Setup-1.0.0.exe`

---

## Changelog

### v1.1.4
- **Model download progress**: the first-run model download now shows its progress in the status bar, for example "Downloading Qwen3 30B: 7.5 of 17.3 GB (43%), 25 MB/s, about 7 min left". It used to say "Checking model files..." for the whole download.
- **Stalled downloads fail clearly**: if no data arrives for 60 seconds, the download stops with that reason instead of waiting forever.
- **Fixed false stalls**: a download started from the window thread never received its progress events and would have been treated as stalled.

### v1.1.3
- **Themed Explorer scrollbar**: the Explorer now has a slim purple-to-cyan scrollbar that widens on hover, instead of the black Windows one. Drag it, click the track to page, or use the mouse wheel. Long file names no longer add a horizontal scrollbar.

### v1.1.2
- **Fixed garbled buttons**: buttons drew on top of each other's text and icons because they never cleared the shared drawing buffer.
- **DriversGet look**: navy surfaces instead of black, purple-to-cyan accents, gradient primary buttons, a purple night scene on the Welcome page and glowing orbs that drift behind it.
- **Animations**: buttons fade on hover, the active rail item grows a gradient bar, and stars twinkle on the Welcome card. Animations pause while the page is hidden or the window is minimized.
- **Consistent colors**: removed the Mica backdrop from the main window. It blended the desktop into dark areas, so panels showed in mismatched shades.
- **Dark scrollbars and dialogs**: Explorer, editors, chat, search and the Review changes, Quick Open and report windows use dark scrollbars and title bars. Review changes has a gradient Apply button.
- **Fewer repaints**: rounded panels no longer reset their clipping region on every paint.

### v1.1.1
- **New look**: a borderless three-pane window with a custom title bar, an icon rail (Explorer, Search, Git, Run, Terminal), file tabs, a Welcome page and an Assistant panel with a model picker.
- **Model Manager redesign**: models are shown as selectable cards with Recommended and Downloaded badges, hardware is shown as chips, and downloads show an animated progress bar. The layout follows display scaling.
- **Correct GPU memory**: VRAM detection through DirectX never worked because the interop declarations were wrong, so GIDE fell back to WMI, which stops at 4 GB. Cards with more memory (for example 12 GB) are now reported correctly and get matching model recommendations.
- **Explorer fix**: opening a folder while Explorer was hidden left the tree on "Loading...".
- **Language servers and the debugger stop completely**: helper processes such as tsserver and Pyright workers used to keep running after a server was stopped. They now run in a job object that ends them all, including when GIDE exits or crashes.
- **Title bar fix**: the minimize, maximize and close buttons were in reverse order.
- **Tests**: the live model check no longer fails when the small test model answers a reasoning question wrong; it checks that GIDE starts the model, gets text back and shuts it down.

### v1.1.0
- Editor with tabs, syntax highlighting, autocomplete, project search and Quick Open.
- Language servers for C#, Python, JavaScript and TypeScript, .NET debugging, an interactive ConPTY terminal and Git staging, diffs and commits.
- Multi-step local agent with change previews and approval.
### v1.0.0
- **GPU acceleration for all vendors**: NVIDIA (CUDA), AMD (Vulkan), and Intel Arc (Vulkan) GPUs are now auto-detected and used for inference. Previously only NVIDIA CUDA was supported.
- **Smart GPU offloading**: Layer count is calculated proportionally based on available VRAM vs model size instead of blindly offloading everything.
- **Runtime dependency management**: VC++ Redistributable is detected and auto-installed at runtime if missing - no more "Bad Image" DLL errors.
- **PATH sanitization**: Python, Anaconda, and other installations with conflicting `vcruntime140.dll` copies are excluded from the server process PATH.
- **Backend auto-upgrade**: If a CPU-only llama.cpp build is detected on a system with a discrete GPU, GIDE automatically re-downloads the correct GPU build (CUDA or Vulkan).
- **Live status feedback**: GUI status bar now shows real-time progress during engine download, dependency checks, and model loading (with elapsed time).
- **Increased startup timeout**: Model loading timeout increased from 30s to 90s to accommodate large models on partial GPU offload.
- **Installer improvements**: VC++ Redistributable detection uses 5 fallback methods. Download uses 3 fallback methods (curl -> PowerShell -> certutil). Post-install verification with actionable error messages.
- **GUI DLL error dialog**: When llama-server fails with a DLL error, a dialog offers to auto-install the fix or shows manual instructions.
- **Fixed path crash**: "The path is not of a legal form" error when launching from shortcuts or without a project folder is resolved.
- **Context menu in GUI mode**: `--dir` argument is now handled in GUI mode (previously only worked in console mode).
- **Inno Setup 7 support**: Build script auto-detects Inno Setup 6 or 7.

### v0.9.0
- **Confirmation dialog**: All file operations (write, patch, delete, rename) now show a confirmation dialog before executing. Lists each file with [CREATE], [MODIFY], [PATCH], [DELETE], or [RENAME] labels.
- **PATCH tool**: New partial-edit tool for modifying sections of existing files without rewriting the entire file. Three-tier matching: exact -> normalized line endings -> fuzzy (trimmed whitespace). Saves tokens and reduces errors on large files.
- **DELETE tool**: Model can now delete files and directories. Path-escape protection prevents deletion outside the project folder.
- **RENAME tool**: Model can move/rename files. Creates destination directories automatically.
- **Auto-nudge**: When the model shows code in markdown but doesn't write it to disk, GIDE automatically sends a follow-up prompt asking it to emit proper tool markers. No user intervention needed.
- **Improved system prompt**: Stronger instructions with concrete examples. Model is told to NEVER use markdown for code that should be written, to use PATCH for small edits and WRITE for new files, and to figure out filenames from the project structure without user input.
- **Better markdown-to-tool conversion**: Now searches the entire response for mentioned filenames (not just 300 chars before each code block). Falls back to matching code blocks with file paths mentioned anywhere in the response.
- **HasUnwrittenCode detection**: Detects when the model dumped 5+ line code blocks in markdown without writing them, triggering the auto-nudge flow.
- **Fuzzy PATCH matching**: Handles indentation mismatches (model outputs spaces, file has tabs) by comparing trimmed lines.

### v0.8.0
- **Context Window Fix**: Stopped injecting entire project file contents into the prompt, preventing context overflow and improving speed. Added support for `<<<TOOL:READ>>>` instead.
- **Port Assignment Fix**: Resolved port exhaustion by dynamically letting the OS assign ephemeral ports.
- **Markdown Inference Fix**: Fixed ambiguous file overwrites when inferring tool commands from markdown.

### v0.7.0
- **Tool execution in GUI**: Model responses with `<<<TOOL:WRITE>>>` markers or markdown code blocks are now parsed and executed automatically (file creation/editing).
- **Full project context**: System prompt includes actual file contents from the project (not just filenames), with blacklist-based filtering to skip binaries.
- **Conversation memory**: Full chat history is sent to the model for multi-turn context, with smart trimming to fit the context window.
- **History persistence**: Chat is saved to `.gide_history.json` in the project folder, reloaded on next session.
- **30-minute timeout**: HTTP timeout increased to 30 minutes for large context generation on CPU.
- **Better error reporting**: 400/timeout errors from llama-server now show the server's response body for debugging.
- **Recursive file scanning**: Reads all source files in subdirectories (skipping build/binary folders).
- **VC++ Redistributable**: Installer now downloads and installs the Visual C++ Runtime automatically via curl.

### v0.6.0
- **New layout**: Prompt/input moved to the bottom of the window, giving AI responses the full vertical space above.
- **Chrome-dark theme**: Switched from purple/creamy-black to a flat dark palette matching GBrowser.
- **Mica backdrop**: DWM Mica effect with subtle gradient glow for visual depth (Win11 22H2+).
- **Region-clipped buttons**: Rounded buttons use Region clipping, eliminating corner artifacts.
- **Download progress**: Real-time percentage, MB downloaded, and speed shown in status bar text.
- **Fixed model URLs**: All download URLs now point to official Qwen GGUF repos (4B, 8B, 14B, 30B-A3B).

### v0.5.0
- **Tool execution**: GIDE can create, edit, and delete files via `<<<TOOL:WRITE>>>` / `<<<TOOL:RUN>>>` markers in model output.
- **Markdown-to-tool conversion**: Responses with code blocks are auto-converted to file-write operations when a path can be inferred.
- **Model download progress**: Status bar shows percentage + speed during model downloads.
- **Settings form**: Added Tools > Model Manager dialog for managing downloaded models.
- **History manager**: Chat history is persisted across sessions.
- **Improved error reporting**: Model engine failures show detailed diagnostics inline in chat.
- **Context menu installer**: "Run GIDE here" added to Windows Explorer folder context menu.

---

## License

See [LICENSE](LICENSE).

## Release and build dependencies

- **Dependencies:** Windows x64, .NET Framework 4.8, Windows PowerShell, tar (Windows or Git for Windows), and Inno Setup 6 or 7 for the installer. The first build fetches pinned terminal packages from NuGet and npm. The app downloads llama.cpp and models separately.
- **Preview build:** run `build.cmd preview` to build `dist\GIDE.exe` and `dist\GIDE-Setup-Preview.exe` without replacing the release installer. The installer includes the terminal assets and optional tool setup script. Run that script as your regular user after installation to add the C# language server and debugger.
- **Version:** update the `VERSION` value in `build.cmd`.
- **Build:** run `build.cmd < nul` from Command Prompt at the repository root to answer its interactive prompt; the installer is written beneath `releases\<version>`.
- **Publish manually:** authenticate `gh` with `gh auth login`, then run `gh release create v<VERSION> <path-to-GIDE-installer.exe> --title "GIDE <VERSION>" --generate-notes`; alternatively create the tag/release in GitHub and upload the installer. Check workflow triggers before publishing manually.

## Code signing policy

See the [project license](LICENSE). See the [Code signing policy](SIGNING.md) for the proposed signing process, privacy information and removal instructions. No application has been submitted by this workflow. Existing downloads have not been signed through this workflow.

## Legal disclaimer

Review generated code and commands before running them. Suggestions can contain errors, expose secrets or change files unexpectedly. Keep work under version control and check third-party license obligations.

This project is provided as is. To the extent permitted by law, the authors and contributors disclaim warranties and liability for harm arising from its use. This notice does not change any applicable license or limit rights that the law protects.
