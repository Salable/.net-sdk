# Contributing

The supported runtime is .NET 10 or later.

## API versions

`versions.json` lists the API versions this package ships. CI and the release workflow build exactly what it lists:

```json
{
  "about": "...",
  "fields": { "version": "...", "spec": "...", "status": "...", "sunset": "..." },
  "versions": [
    { "version": "v1", "spec": "https://salable.app/openapi.yaml", "status": "deprecated", "sunset": "2027-06-30" },
    { "version": "v2", "spec": "https://salable.app/openapi.v2.yaml", "status": "active" }
  ]
}
```

`about` and `fields` are documentation: they describe each property and when to change it, and the scripts ignore them. Only `versions` is read.

| Field | Meaning |
|-------|---------|
| `version` | `v` and a number. It is the value sent on the `version` header. `v1` is the plain client, `new Salable(...)`. Any other version is a factory on it: `v2` gives `Salable.V2(...)`. |
| `spec` | URL of that version's OpenAPI description, or a path relative to the repository root. |
| `status` | `active` or `deprecated`. At least one entry must be active. |
| `sunset` | Optional `YYYY-MM-DD`. Quoted in the deprecation warning. |

To change what is published, edit this file and let the workflows run. No other file needs to change to add or deprecate a version.

`new Salable(...)` is `v1` permanently. Do not repoint it at a newer version: a package upgrade would then change which API version existing code calls, with no compile error where the shapes happen to match.

| Change | Edit | Commit type |
|--------|------|-------------|
| Add a version | Add an entry | `feat:` |
| Deprecate a version | Set `status` to `deprecated`, and `sunset` if there is a date | `feat:` |
| Remove a version | Delete the entry | `feat!:` |

Removing a version also means moving the hand-written tests and the README examples off it. The tests name a version in one place, `tests/Salable.Sdk.Tests/TestClient.cs`. Once `v1` is removed there is no `new Salable(...)`; `Salable` remains as the home of the `Salable.V2(...)` entry points.

## Generated client

`src/Salable.Sdk/Generated/` is not committed, and git ignores it. Do not edit those files. `scripts/generate.sh` rebuilds the whole directory from `versions.json`:

- `Generated/V1/`, `Generated/V2/`, and so on: one Kiota client per version. `v1` is in the namespace `Salable.Client`; later versions are in `Salable.Client.V2`, `Salable.Client.V3`.
- `Generated/Versions.g.cs`: the `Salable` client for `v1`, the `Salable.V2(...)` entry points and `SalableV2` client classes for later versions, and `Salable.ApiVersions`.

Everything the versions share (authentication, retries, the User-Agent, the version header) is hand-written in `src/Salable.Sdk/SalableBase.cs` and does not name a version. Changes that should survive regeneration belong there. Changes to the API surface belong in the published spec; the SDK generates from it unmodified.

The specs are not committed either. `generate.sh` downloads each one into `specs/` on every run. It needs [Kiota](https://github.com/microsoft/kiota) 1.40, `jq`, and `curl`:

```bash
./scripts/generate.sh
dotnet test
```

CI packs `Salable.SDK` after generating. The symbols package (`.snupkg`) embeds the generated source, so a debugger can step into a request method.

## Checks

The PR workflow generates a client for each version in `versions.json` with Kiota 1.40.0, tests, and packs. It uploads `Salable.SDK.<version>.nupkg` and the matching `.snupkg`. Locally, generate first. The build fails with a clear message when `Generated/Versions.g.cs` is absent.

One test checks every built version without naming any: each has an entry point, the right request builders, and sends its own `version` header.

## Commits and versions

Use conventional commits. `feat` and `fix` drive minor and patch releases. A breaking spec change uses `feat!:` or a `BREAKING CHANGE:` footer.

A push to `main` or `beta` runs the Release SDK workflow. The Salable API pipeline dispatches it when the published spec changes, and you can also run it by hand from the Actions tab. Every run downloads the spec for each version in `versions.json` once, runs the pull request checks on every supported .NET version against those specs, then generates, tests, and releases from the same files. A dispatched run adds an empty `fix: openapi spec updated` commit so a patch version is cut.

`1.0.0` is published from `main`. A push to `main` tags the next stable version. The `beta` branch remains the prerelease line.

## Publishing

Publish the preview from the `beta` branch. It generates, tests, packs, and pushes both packages to NuGet through the trusted publishing policy. The publish job uses the `nuget` GitHub environment. The repository secret is `NUGET_USER`, set to the nuget.org package owner `salable`. The same version pushed again is left in place. The package id is `Salable.SDK`. NuGet will not select a beta for a dependency on `1.0.0`.
