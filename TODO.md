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
