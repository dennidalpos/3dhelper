# Contributing to 3dhelper

Thank you for your interest in 3dhelper.

## Before you start

- Read [README.md](README.md) for the prerequisites and the build and test commands.
- For a bug or an idea, open an issue first using the matching form, so the change can be discussed before work starts.
- Security problems are never reported in public issues: follow [SECURITY.md](SECURITY.md).

## Making a change

1. Keep the change focused on a single topic.
2. Run `dotnet test 3dhelper.slnx` and make sure it passes. GitHub Actions runs the same tests on every pull request. They cover the interface logic, plus keys and accessible names in the main views, not layout, rendering or the 3D viewer: try those changes by hand.
   If you change library operations, imports or the main views, also run `dotnet run --project tools/ui-checks`. GitHub Actions doesn't run it: it needs an unlocked Windows session, opens windows and sends demo files to the Recycle Bin.
   `LibraryIndex` keeps a database connection open: dispose it in tests before deleting their temporary folder.
   Analyzers run during the build and every warning is an error: fix it, or turn it off in `.editorconfig` with the reason next to it. Run `dotnet format whitespace 3dhelper.slnx` before committing; GitHub Actions checks the format and the PowerShell scripts too.
   Reuse the controls and styles in `src/ThreeDHelper.App/Controls` before adding new markup.
3. Use synthetic data only: no secrets, personal data, host paths or models you are not allowed to share in code, tests, screenshots or issues.
4. Open a pull request and fill in the template.

## Licensing

Contributions are accepted under the project's [MIT License](LICENSE).

Participation is governed by the [Code of Conduct](CODE_OF_CONDUCT.md).
