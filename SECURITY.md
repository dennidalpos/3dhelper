# Security Policy

## Supported versions

Only the latest release and the latest commit on the `main` branch are supported.

## Reporting a vulnerability

Please do not open a public issue for security problems.

Use GitHub's private vulnerability reporting: open the **Security** tab of this repository and choose **Report a vulnerability**. Include the affected feature (ZIP import, 3D file readers, reorganization, Thingiverse), reproduction steps and the impact you observed. Remove personal paths and account data from any evidence you attach.

You can expect an acknowledgement within a few days. Confirmed issues are fixed on `main` and disclosed after a fix is available.

## Scope notes

- 3dhelper opens ZIP, STL, 3MF and OBJ files downloaded from the internet: a file that writes outside the library folder or crashes the app is in scope.
- The Thingiverse tab is a WebView2 browser with its own profile in `%LOCALAPPDATA%\3dhelper\browser`. Sign-in happens on the site: 3dhelper never reads passwords or cookies, only whether the page shows a signed-in user.
- The installer is not code-signed. Compare its SHA-256 with the one in the release notes.
- Dependencies are monitored with Dependabot, the code with CodeQL, and secrets with secret scanning and push protection.
