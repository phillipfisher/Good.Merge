# Build and test

Needs the .NET SDK from [global.json](../global.json).

```bash
dotnet test                       # all library tests; works on Windows, macOS and Linux
dotnet run --project src/Good.Merge.Cli -- validate path/to/zone.goodmerge
```

`packages/` contains Good.Frame and the Good.Family client packages, which are not published yet. To update them, build them as described in Good.Frame and copy the `.nupkg` files.

`python eng/update_content.py ../Good.Merge.Content` pins the published content again (bundled zone, catalog snapshot, preview pictures, test theme) and records the commit in `eng/content.lock.json`.
