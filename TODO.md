# To do

## Publish to winget

So that `winget install knilecrack.skocko` works. Needs a pull request to
[microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) with a manifest for each release.

1. `winget install Microsoft.WingetCreate`
2. `wingetcreate new https://github.com/knilecrack/skocko/releases/download/v0.1.0/skocko.exe`
   (or the newest release). Installer type: **portable**. Identifier `knilecrack.skocko`, licence MIT.
3. Let it submit the pull request (needs a GitHub token) and wait for validation.
4. For later releases: `wingetcreate update knilecrack.skocko --version <new> --urls <new url> --submit`

Known before starting:

- Validation runs Defender and SmartScreen on the exe. It is unsigned and installs a keyboard hook, so it
  may need a manual review.
- A portable package only places the exe and adds a `skocko` command. It does not start it, register it
  for logon or ship `skocko.ini`: say so in the README (`skocko`, `skocko --startup on`, `skocko --config`).

## Sign the exe through SignPath Foundation

Free code signing for open-source projects: <https://signpath.org/>. The exe would show SignPath Foundation
as its publisher instead of "unknown publisher". Do this before winget: a signed exe has a better chance
in winget's validation.

1. Build releases with a GitHub Actions workflow instead of locally (`dotnet publish src -c Release` on a
   Windows runner with the .NET 11 SDK, triggered by a version tag). SignPath requires a fully automated
   build from the repository.
2. Turn on two-factor authentication for the GitHub account.
3. Add the code signing policy and the attribution line SignPath asks for to the README.
4. Apply on signpath.org, then add their signing step to the workflow.

Already met: MIT licence, public repository, a prior release (v0.1.0).

Signing does not give instant SmartScreen trust (that builds up with downloads), and it does not stop an
antivirus from blocking the `irm | iex` install command.
