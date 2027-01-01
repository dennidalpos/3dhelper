# Contributing to 3dhelper

Thank you for your interest in 3dhelper.

## Before you start

- Read [README.md](README.md) for the prerequisites and the build and test commands.
- For a bug or an idea, open an issue first using the matching form, so the change can be discussed before work starts.
- Security problems are never reported in public issues: follow [SECURITY.md](SECURITY.md).

## Making a change

1. Keep the change focused on a single topic.
2. Run `dotnet test 3dhelper.slnx` and make sure it passes. Try interface changes by hand: the tests do not cover the interface.
   Reuse the controls and styles in `src/ThreeDHelper.App/Controls` before adding new markup.
3. Use synthetic data only: no secrets, personal data, host paths or models you are not allowed to share in code, tests, screenshots or issues.
4. Open a pull request and fill in the template.

## Licensing

Contributions are accepted under the project's [MIT License](LICENSE).

Participation is governed by the [Code of Conduct](CODE_OF_CONDUCT.md).
