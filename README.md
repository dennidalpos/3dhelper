<h1 align="center">3dhelper</h1>

<p align="center">
  <strong>Keep your 3D printing projects in order.</strong><br />
  A Windows app that indexes your folders of STL, 3MF and OBJ files, shows previews and photos, and proposes a category for every new download.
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

- **Library:** category tree with your own categories and the Thingiverse ones, adjustable thumbnails, and search by name, author, Thingiverse code, notes or file. Sort by name, author, category or file date. Each card shows the preview, title, author, number of models, category and Thingiverse code; the folder name is in its tooltip. A project made of several files shows how many in the corner of its preview, with their types in the tooltip: models and source files, such as CAD and G-code, count; texts and photos don't. Choosing a project in the tree opens it and shows the rest of its category. Opening one from the list highlights it in the tree, with the categories that contain it, and leaves the list as it is.
- **Keyboard:** Ctrl+F searches, Ctrl+S saves the project details and F5 reads the library again.
- **Folders:** the library holds one or more independent folders, shown together. The **Cartelle** button in the toolbar adds, removes, opens or reorders them, and the first one is the main folder; a filter shows one folder at a time, and with more than one folder each card says which one it comes from. Adding a folder reads it without touching it, then proposes to normalize it. Removing a folder never deletes files. Categories merge across folders; renaming one renames it in every folder that has it. Each folder keeps its own scan, watch and reorganization, and a disconnected folder doesn't block the others: its projects stay visible but dimmed and read-only until it's back, and then the app reads it again on its own. If you renamed a category in the meantime, the app offers to rename it there too.
- **Duplicates:** the same project in two folders gets a badge. The match uses its source address or, when that is missing, the content of its models. Without a source address, an incomplete copy gets no badge: the compact list and the project panel say how many models are identical. **Unifica…** lists all the copies, asks which one to keep, adds only the missing files to it and moves the others to the Recycle Bin. **Annulla unificazione…** brings them back.
- **Project details:** the category and the origin folder are shown above the buttons. The **Scheda** tab holds only title, category, author, code, license and notes. If you leave a project with unsaved edits, the app asks whether to save them. **Preferito** (favorite) is saved as soon as you click it.
- **Delete:** **Elimina…** moves a project to the Recycle Bin, or deletes it permanently after a second, explicit confirmation where Enter cancels. The bin icon under the viewer, the Delete key and **Foto e file → Elimina file…** do the same for a single file; the project keeps its other files. Loose files and **Varie** folders delete only their own files, never the projects next to them.
- **3D viewer:** right-drag rotates, middle-drag or Shift+right-drag pans, the wheel zooms, and a click on the cube changes the view. Arrow keys, + and − and Home work too.
- **Slicer:** the app finds the installed slicers and asks which one to use the first time you open a model. If there are none, pick a program or open the official download page of a popular one.
- **Variants and photos:** models and photos of a project share one strip. Click a model for the 3D viewer, or a photo to see it large. Text files open in the app too.
- **Previews:** four views of each STL, 3MF and OBJ, rendered in the background.
- **New downloads:** choose the folders to watch. When a ZIP, a model or a project folder arrives there, or in the library, the app proposes a category. Nothing is imported until you confirm. If the project already exists, only the missing files are added. The main library folder is the default destination; with more than one, the import dialog lets you choose the destination per item.
- **Thingiverse:** browse and search the site in a built-in browser. Your downloads go straight to the category confirmation. The browser can remember your password, and you stay signed in until you choose **Disconnetti**. The badge shows the state in words next to a coloured dot.
- **Reorganize:** shows where every file will go, applies only what you confirm, and can be undone. **Interrompi** stops a long reorganization or import after the current project: what is done stays and can be undone. It works on one folder at a time and never moves files across folders. It can also propose the Thingiverse category for each existing project.
- **File names:** **Riordina** and new imports use `snake_case` for files, projects and categories. The readable title stays in the project's details. OBJ files with materials, and SCAD scripts when a project has more than one, keep their names because they may refer to each other.
- **Your categories:** create, rename and, when empty, remove them from the app.
- **Manual import:** ZIPs, models and folders, also by drag and drop.
- **Undo an import:** **Annulla importazione…** in the project panel moves the imported files to the Recycle Bin and brings the original back. Files you changed or added later stay.
- **STL edits:** rotate, scale, convert inches and millimetres, drop to the plate and center, always saved as a new copy. Numbers accept a comma or a point.

The interface and the category names are in Italian only. Categories come from the words in project names and model file names.

## Getting started

1. Download the setup from the [latest release](https://github.com/dennidalpos/3dhelper/releases/latest). It includes .NET and installs for the current user, without administrator rights. It isn't code-signed, so SmartScreen may warn you: choose **More info → Run anyway**.
2. Start 3dhelper and choose a folder that holds your projects. Add more anytime from **Cartelle**, in the toolbar or in **Impostazioni**.
3. Open **Riordina** to review the proposed order. Nothing moves until you confirm.

To have new downloads proposed automatically, add your download folder in **Impostazioni → Cartelle analizzate**. After you confirm an import, the original goes to the Recycle Bin; you can turn this off.

To update, close the app and run the new setup: your data stays. After 0.8.3, settings from the old single-folder versions are no longer converted: add your folder again from **Cartelle**, its files stay as they are. Coming from 0.2, add the folders to watch again too; ZIPs are no longer extracted on their own, and your earlier categories stay as personal ones until you choose **Riordina → Proponi categorie Thingiverse**. The old Thingiverse token is unused: you can delete `3dhelper/thingiverse` from Windows Credential Manager.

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

With Inno Setup 7 installed, `./build/build-installer.ps1` creates the setup in `artifacts\installer`, named with the version and an incrementing build number (`3dhelper-0.8.3-build.N-setup.exe`); each run keeps only the latest setup and removes the older ones. The version is set in `Directory.Build.props`.

| Path | Content |
|---|---|
| `src/ThreeDHelper.Core` | 3D formats, renderer, name and category rules. No external dependencies |
| `src/ThreeDHelper.Infrastructure` | Library scanning, SQLite index, import, reorganization, Thingiverse |
| `src/ThreeDHelper.App` | WPF interface (MVVM). The library view model is split by topic in `ViewModels/Library`, shared controls and styles are in `Controls`, the Direct3D 11 viewer in `Rendering` and `Views/ModelViewer` |
| `tests/ThreeDHelper.Tests` | xUnit tests, including view-model tests for the interface logic, in one folder per area; shared helpers are in `Support` |
| `tools` | Interface checks (`ui-checks`), shutdown and memory checks, icon script |

Set `THREEDHELPER_DATA` to keep the app data in another folder while testing. That folder has its own browser profile, so the Thingiverse sign-in is separate too.

View-model tests cover status messages, unsaved edits, favorites, filters, new-file proposals, categories, multiple folders (adoption, per-folder reorganization, order, import destination, removal, disconnection, duplicates), unify and import with their undo, and deletion of projects and files. View tests cover the Delete key, shortcuts, files dragged onto the window, the file count on the smallest cards, number fields, the smallest window, keyboard splitters and accessible names. GitHub Actions builds with the .NET and threading analyzers, checks the format and the PowerShell scripts, and runs every test on each push to `main` and on each pull request. `tools/check-shutdown.ps1` and `tools/check-memory.ps1` are repeatable UI Automation checks for app shutdown and memory. `dotnet run --project tools/ui-checks` builds the app, creates a demo library and drives the real interface in about a minute: unify, delete, reorganize and import with their undo, **Interrompi**, a disconnected folder, an unreachable network folder and accessible names. It needs an unlocked Windows session, sends demo files to the real Recycle Bin and leaves screenshots in `artifacts/ui-checks`. It sees only the current Windows theme; the xUnit tests check the file count in both. Add `-- --only file` to run one group (`file`, `importazione`, `interrompi`, `viste` or `avvio`), or `-- --exe <path>` to check an app that is already built. It prints how long each check takes; a busy computer or disk makes the times longer. Rendering, the 3D viewer, photos and the Thingiverse browser are still checked by hand.

**Checks on a real library.** They reorganize every file and then undo it, so run them on a folder you have a copy of:

```powershell
$env:THREEDHELPER_REAL_LIBRARY = 'D:\test-folder'
dotnet test 3dhelper.slnx --filter Category=Real
```

## Known limits

- The Thingiverse tab needs the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), already present on Windows 11. If the site asks you to prove you are human, you complete the check yourself: the app doesn't bypass it.
- STEP, F3D, SCAD and G-code files are listed without a preview.
- The app can't read passwords saved in Chrome, Edge or other browsers: sign in to Thingiverse once in the built-in browser.
- Tags saved by earlier versions are kept and still searchable, but can't be edited in the app.
- Only ZIP archives are imported, not RAR or 7z. ZIPs inside a ZIP are opened one level deep.
- **Annulla importazione…** is available for 30 days, as long as the original is still in the Recycle Bin (if it was moved there) and the project hasn't been moved. It doesn't work on drives without a Recycle Bin. A project folder that was already in the library is only moved by the import: undo that from **Riordina**. A file downloaded in the Thingiverse tab has no original to bring back: the project goes to the Recycle Bin.
- If another program keeps the disk busy, the first reading of the library after the app starts can take a few seconds longer.
- Undoing a reorganization only finds files that are still in the library.
- The proposed category can be wrong: correct it in the project's **Scheda** tab, then use **Riordina**.
- Duplicates without a source address are recognized only after the previews have been created. An incomplete copy is reported only if all its models, at least two, are also in the other copy.
- **Annulla unificazione…** is available for 30 days, as long as the copies are still in the Recycle Bin and the project hasn't been moved. Copies on USB sticks and network folders, which usually have no Recycle Bin, can be kept but not removed by **Unifica…**.
- On those same drives **Elimina…** can only delete permanently, with the second confirmation, and the originals of an import stay where they are.

## License

[MIT](LICENSE). Third-party components are listed in [CREDITS.md](CREDITS.md). Bugs and ideas: see [CONTRIBUTING.md](CONTRIBUTING.md). The 3D models you organize stay under their authors' licenses.
