# Contributing

The supported runtime is .NET 10 or later.

## Generated client

`src/Salable.Sdk/Generated/` is not committed. Kiota writes it from `openapi.yaml`, and git ignores that directory. Do not edit those files. Changes that should survive regeneration belong in `src/Salable.Sdk/` outside `Generated/`, or in `openapi.yaml`.

CI generates that client, then packs `Salable.SDK`. The symbols package (`.snupkg`) embeds the generated source, so a debugger can step into a request method.

`openapi.yaml` is the pinned description. To refresh it from the published spec:

```bash
curl -fsSL https://salable.app/openapi.yaml -o openapi.yaml
ruby scripts/prepare-openapi.rb
```

`scripts/prepare-openapi.rb` is safe to run again. It names anonymous object schemas, types `limit` as an integer and `includeArchived` as a boolean, adds 403 and 404 error bodies, and adds discriminators where object unions already expose a unique `const` property.

Regenerate the client with [Kiota](https://github.com/microsoft/kiota) 1.35, then test:

```bash
./scripts/generate.sh
dotnet test
```

## Checks

CI fetches nothing extra for the client: it generates from the pinned `openapi.yaml` with Kiota 1.35.0, tests, and packs. The workflow uploads `Salable.SDK.<version>.nupkg` and the matching `.snupkg`. Locally, generate first. `dotnet test` fails with a clear message when `Generated/SalableClient.cs` is absent.

## Commits and versions

Use conventional commits. `feat` and `fix` drive minor and patch releases. A breaking spec change uses `feat!:` or a `BREAKING CHANGE:` footer.

A push to `beta` or `main` runs the Release SDK workflow. You can also run it by hand from the Actions tab. Publish the preview from the `beta` branch. It generates, tests, packs, and pushes both packages to NuGet through the trusted publishing policy. The publish job uses the `nuget` GitHub environment. The repository secret is `NUGET_USER`, set to the nuget.org package owner `salable`. The same version pushed again is left in place. The package id is `Salable.SDK`. NuGet will not select a beta for a dependency on `1.0.0`.

Merge `beta` into `main` only after the OpenAPI names have settled. A push to `main` is the stable `1.0.0` line, which is the compatibility promise. Until that merge, do not push these commits to `main`.
