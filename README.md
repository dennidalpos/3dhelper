<h1 align="center">3dhelper</h1>

<p align="center">
  <strong>Keep your 3D printing projects in order.</strong><br />
  A Windows app that indexes a folder of STL, 3MF and OBJ files, shows previews and photos, and proposes a category for every new download.
</p>

<p align="center">
  <img alt="Windows 10/11 x64" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D4?logo=windows&logoColor=white" />
  <img alt=".NET 11" src="https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white" />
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

- **Library:** category tree with your own categories and the Thingiverse ones, adjustable thumbnails, and search by name, author, Thingiverse code, notes or file.
- **Variants and photos:** models and photos of a project share one strip. Click a model for the 3D viewer, or a photo to see it large. Text files open in the app too.
- **Previews:** four views of each STL, 3MF and OBJ, rendered in the background.
- **New downloads:** choose the folders to watch. When a ZIP, a model or a project folder arrives there, or in the library, the app proposes a category. Nothing is imported until you confirm. If the project already exists, only the missing files are added.
- **Thingiverse:** browse and search the site in a built-in browser. Your downloads go straight to the category confirmation. A badge shows whether you are signed in.
- **Reorganize:** shows where every file will go, applies only what you confirm, and can be undone. It can also propose the Thingiverse category for each existing project.
- **Your categories:** create, rename and, when empty, remove them from the app.
- **Manual import:** ZIPs, models and folders, also by drag and drop.
- **STL edits:** rotate, scale, convert inches and millimetres, drop to the plate and center, always saved as a new copy.

The interface and the category names are in Italian only. Categories come from the words in project names and model file names.

### Not released yet

These changes are in `main` and will be released as 0.4.0. The picture above shows the new viewer, but not yet the new cards:

- If you leave a project, close the app or start a reorganization with unsaved edits, the app asks whether to save them.
- **Preferito** (favorite) is saved as soon as you click it. The other project fields still need **Salva dati**.
- In small windows the project form stays visible below the 3D viewer. Drag the handle between them to share the space.
- The 3D viewer is new: large models open faster and use much less memory. Right-drag rotates, middle-drag or Shift+right-drag pans, the wheel zooms, and a click on the cube changes the view. Arrow keys, + and − and Home work too.
- **Cards:** each project shows its preview, file name, author, number of models and Thingiverse code. Its **Scheda** holds only title, category, author, code, license and notes. Tags already saved are kept and still searchable, but no longer edited in the app.
- **File names:** **Riordina** and new imports use `snake_case` for files, projects and categories. The readable title stays in the project's details. OBJ files with materials, and SCAD scripts when a project has more than one, keep their names because they may refer to each other.
- **Slicer:** the app finds the installed slicers and asks which one to use the first time you open a model. If there are none, pick a program or open the official download page of a popular one.
- **Thingiverse sign-in:** the built-in browser can remember your password, and you stay signed in until you choose **Disconnetti**. The app can't read passwords saved in Chrome, Edge or other browsers, so sign in once. The badge is now a dot: green means signed in, yellow signed out, red a check to complete, grey not known yet.
- Empty searches, an empty library and disabled actions are easier to understand.

## Getting started

1. Download the setup from the [latest release](https://github.com/dennidalpos/3dhelper/releases/latest). It includes .NET and installs for the current user, without administrator rights. It isn't code-signed, so SmartScreen may warn you: choose **More info → Run anyway**.
2. Start 3dhelper and choose the folder that holds your projects.
3. Open **Riordina** to review the proposed order. Nothing moves until you confirm.

To have new downloads proposed automatically, add your download folder in **Impostazioni → Cartelle analizzate**. After you confirm an import, the original goes to the Recycle Bin; you can turn this off.

To update, close the app and run the new setup: your data stays. Coming from 0.2, ZIPs are no longer extracted on their own, and your earlier categories stay as personal ones until you choose **Riordina → Proponi categorie Thingiverse**. The old Thingiverse token is unused: you can delete `3dhelper/thingiverse` from Windows Credential Manager.

A reorganized project looks like this:

```
category\project_name\
  files\   models         images\  photos
  docs\    text files     source\  CAD and G-code
  .3dhelper\project.json  title, category, source, author, license, notes
```

What you type about a project lives only in its `project.json`. Index, previews, browser profile and the reorganization journal are in `%LOCALAPPDATA%\3dhelper` and stay there after uninstalling.

## Build from source

You need the .NET 11 SDK on Windows.

```powershell
dotnet build 3dhelper.slnx
dotnet test 3dhelper.slnx
dotnet run --project src/ThreeDHelper.App
```

With Inno Setup 7 installed, `./tools/build-installer.ps1` creates the setup in `artifacts\installer`. The version is set in `Directory.Build.props`.

| Path | Content |
|---|---|
| `src/ThreeDHelper.Core` | 3D formats, renderer, name and category rules. No external dependencies |
| `src/ThreeDHelper.Infrastructure` | Library scanning, SQLite index, import, reorganization, Thingiverse |
| `src/ThreeDHelper.App` | WPF interface (MVVM). Shared controls and styles are in `Controls`, the Direct3D 11 viewer in `Rendering` and `Views/ModelViewer` |
| `tests/ThreeDHelper.Tests` | xUnit tests; they do not cover the interface |

Set `THREEDHELPER_DATA` to keep the app data in another folder while testing. That folder has its own browser profile, so the Thingiverse sign-in is separate too.

## Known limits

- The Thingiverse tab needs the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), already present on Windows 11. If the site asks you to prove you are human, you complete the check yourself: the app doesn't bypass it.
- STEP, F3D, SCAD and G-code files are listed without a preview.
- Only ZIP archives are imported, not RAR or 7z. A ZIP inside another ZIP is not extracted.
- An import can't be undone from **Riordina**: delete the project and, if needed, restore the ZIP from the Recycle Bin.
- Undoing a reorganization only finds files that are still in the library.
- The proposed category can be wrong: correct it in the project's **Scheda** tab, then use **Riordina**.

## License

[MIT](LICENSE). Third-party components are listed in [CREDITS.md](CREDITS.md). Bugs and ideas: see [CONTRIBUTING.md](CONTRIBUTING.md). The 3D models you organize stay under their authors' licenses.
