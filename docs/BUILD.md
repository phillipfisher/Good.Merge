# Build and test

Needs the .NET SDK from [global.json](../global.json).

```bash
dotnet test                       # all library tests; works on Windows, macOS and Linux
dotnet run --project src/Good.Merge.Cli -- validate path/to/zone.goodmerge
```

## The app

Install the MAUI workloads once with `dotnet workload install maui` (`maui-android` on Linux). The app is in the solution, but `dotnet build` and `dotnet test` on the solution skip it, so that the libraries need no workloads.

```bash
dotnet build src/Good.Merge.App -f net11.0-windows10.0.19041.0
dotnet build src/Good.Merge.App -f net11.0-android -t:Run
dotnet build src/Good.Merge.App -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64   # on a Mac
dotnet publish src/Good.Merge.App -f net11.0-android -c Release                          # apk and aab
```

[CI](../.github/workflows/ci.yml) runs the tests and all three builds on every push to `main`.

Without Good Family on the device, Good.Frame offers one local player. On Windows, a debug build reads the players from another folder when `GOODFAMILY_TEST_STORE` is set, so that testing never touches the real family.

**macOS** is not a target yet. The libraries run there and the app's Apple code is written for UIKit, but Good.Frame and Good.Family.Client have no Mac Catalyst build. Once they do: add `net11.0-maccatalyst` to `TargetFrameworks`, copy `Platforms/iOS` to `Platforms/MacCatalyst`, and check the file dialogs, the App Group and keyboard control.

## TestFlight

The [iOS TestFlight](../.github/workflows/ios-testflight.yml) action is started by hand from `main`. It runs the tests, builds and signs the app, and checks its bundle ID, version, provisioning profile and App Group.

- **Without the box ticked** App Store Connect only validates the build. Nothing is uploaded.
- **With the box ticked** it uploads the build to TestFlight. The candidate icon needs the owner's approval first, see [RELEASE](RELEASE.md).

The build number is `<run>.<attempt>`; raise `ApplicationDisplayVersion` for a new version. The signing secrets have the same names as in Good.Family. The provisioning profile must be an App Store profile for `com.phillipfisher.goodmerge` with the App Group `group.com.phillipfisher.goodgames`.

## Tools

- `goodmerge simulate <zone>` plays a zone automatically and reports how many taps it needs.
- `goodmerge testsave <zone> <output> <actions>` writes a save in the middle or at the end of a zone, with the next project ready to deliver. Import it in the app to test later stages.
- `python eng/strings.py check` finds texts that are missing or unused.

## Packages and content

`packages/` contains Good.Frame and the Good.Family client packages, which are not published yet. To update them, build them as described in Good.Frame and copy the `.nupkg` files.

`python eng/update_content.py ../Good.Merge.Content` pins the published content again (bundled zone, catalog snapshot, preview pictures, test theme) and records the commit in `eng/content.lock.json`.
