# Contributing to FlexTFTP

Use English for code identifiers, source comments, test descriptions, user interface text, logs, documentation, release notes, and commit messages. Use English for GitHub issues, pull requests, reviews, and discussions, including titles, descriptions, and comments.

Keep generated comments in English whenever you regenerate Visual Studio designer files.

## Windows installer releases

CI tests the Release build, installs the Beta package on Windows, and publishes a Beta prerelease from a successful build of `main`. GitHub retains the five most recent published Betas.

Run the **Release FlexTFTP** workflow on `main` to publish a Stable release. Release Please prepares a release pull request using Conventional Commits. If GitHub holds the release pull request’s Windows run for approval, approve it from the pull request’s **Checks** tab. The release workflow waits for that check to pass before merging. It then builds the Stable installer from the merge commit, runs the same installer test, and publishes the installer and update feed together.

To build an installer locally with the .NET 8 SDK and PowerShell, run `./scripts/build-installer.ps1 -Version 5.3.0`. Use `-Version 5.3.1-beta.1 -Channel beta` for a Beta package. Find the installer and its update files under `artifacts/releases/<version>`.
