<h1 align="center">3dhelper</h1>

<p align="center">
  <strong>Keep your 3D printing projects in order.</strong><br />
  A Windows app that indexes a folder of STL, 3MF and OBJ files, shows previews, sorts everything by category and unpacks downloaded ZIPs on its own.
</p>

<p align="center">
  <img alt="Windows 10/11 x64" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D4?logo=windows&logoColor=white" />
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" />
  <img alt="Interface in Italian" src="https://img.shields.io/badge/interface-Italian-6C3FC5" />
  <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-green" />
</p>

<p align="center">
  <a href="https://github.com/dennidalpos/3dhelper/releases/latest"><strong>⬇ Download for Windows</strong></a>
  ·
  <a href="docs/README.it.md">Leggi in italiano</a>
</p>

<p align="center">
  <img src="docs/images/library.png" alt="3dhelper library with a demo project, its variants and the 3D viewer" width="900" />
</p>

---

## Features

- **Library:** category tree, thumbnails, and search by name, tag, author, notes or file. Browsing never changes your projects.
- **Variants:** every model of a project appears in a strip of thumbnails that scrolls with the mouse wheel. Click one to open it in the 3D viewer.
- **Previews:** four views of each STL, 3MF and OBJ, rendered in the background.
- **Reorganize:** shows where every file will go, applies only what you confirm, and can be undone.
- **Automatic ZIPs:** a ZIP with at least one STL, 3MF or OBJ found in the library is extracted into the matching category, then moved to the Recycle Bin. If the project already exists, only the missing files are added. You can turn this off, or extend it to new ZIPs in your Downloads folder.
- **Manual import:** ZIPs, models and folders, also by drag and drop.
- **STL edits:** rotate, scale, convert inches and millimetres, drop to the plate and center, always saved as a new copy.
- **Thingiverse:** search in the browser and import the downloaded ZIP. Direct search is currently blocked by the site, see [Known limits](#known-limits).

The interface and the category names are in Italian only. Categories come from the words in project names, tags and model file names.

## Getting started

1. Download the setup from the [latest release](https://github.com/dennidalpos/3dhelper/releases/latest). It includes .NET and installs for the current user, without administrator rights. It isn't code-signed, so SmartScreen may warn you: choose **More info → Run anyway**.
2. Start 3dhelper and choose the folder that holds your projects.
3. Open **Riordina** to review the proposed order. Nothing moves until you confirm.

**Automatic extraction is on by default for the folder you choose.** If you want to keep your ZIPs where they are, turn it off in **Impostazioni**.

A reorganized project looks like this:

```
Category\Project name\
  files\   models         images\  photos
  docs\    text files     source\  CAD and G-code
  .3dhelper\project.json  category, tags, source, author, license, notes
```

What you type about a project lives only in its `project.json`. Index, previews and the reorganization journal are in `%LOCALAPPDATA%\3dhelper` and stay there after uninstalling.

## Build from source

You need the .NET 10 SDK on Windows.

```powershell
dotnet build 3dhelper.slnx
dotnet test 3dhelper.slnx
dotnet run --project src/ThreeDHelper.App
```

With Inno Setup 6 installed, `./tools/build-installer.ps1` creates the setup in `artifacts\installer`. The version is set in `Directory.Build.props`.

| Path | Content |
|---|---|
| `src/ThreeDHelper.Core` | 3D formats, renderer, name and category rules. No external dependencies |
| `src/ThreeDHelper.Infrastructure` | Library scanning, SQLite index, import, reorganization, Thingiverse |
| `src/ThreeDHelper.App` | WPF interface (MVVM) |
| `tests/ThreeDHelper.Tests` | xUnit tests; they do not cover the interface |

Set `THREEDHELPER_DATA` to keep the app data in another folder while testing. A new model site is a new implementation of `IModelSource`.

## Known limits

- Thingiverse search and download inside the app don't work yet: the site's anti-bot check blocks the requests before reading the token.
- STEP, F3D, SCAD and G-code files are listed without a preview.
- Only ZIP archives are imported, not RAR or 7z. A ZIP inside another ZIP is not extracted.
- Automatic extraction can't be undone from **Riordina**: delete the project and, if needed, restore the ZIP from the Recycle Bin.
- Undoing a reorganization only finds files that are still in the library.
- The automatic category can be wrong: correct it in the project's tab, then use **Riordina**.

## License

[MIT](LICENSE). Third-party components are listed in [CREDITS.md](CREDITS.md). Bugs and ideas: see [CONTRIBUTING.md](CONTRIBUTING.md). The 3D models you organize stay under their authors' licenses.
