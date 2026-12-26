# Releasing DbPilot

Publishing a GitHub release publishes DbPilot to nuget.org as `JainilTailor.DbPilot`. The workflow is `.github/workflows/publish.yml`.

## Steps

1. Set the new version in `src/DbPilot/DbPilot.csproj`, for example `<Version>1.0.0</Version>`, in the pull request that finishes the release. It is the only place the version is set, and `dbpilot --version` reports it.
2. Merge the pull request, and wait for CI to pass on `main`.
3. Publish a GitHub release whose tag is `v` and the version, for example `v1.0.0`. For a preview such as `1.0.0-preview.1`, mark the release as a pre-release.

The Publish workflow then:

- **Stops if the tag does not match** the project's version, so a release can never publish the wrong number
- **Builds and packs** the tool, then installs it from that package and checks `dbpilot --version`
- **Signs in to nuget.org** with trusted publishing, and pushes the package
- **Retries the install from nuget.org until it works**, which can take up to an hour while nuget.org validates and indexes the version, then checks `dbpilot --version` again

A version on nuget.org can be unlisted, which hides it from searches, but never deleted or replaced. A mistake is fixed by publishing the next version.

## How it signs in to NuGet

There is no stored API key. nuget.org has a trusted publishing policy, under the `jainiltailor` account, that accepts only this repository's `publish.yml`:

| Setting | Value |
|---|---|
| Repository owner | `jainiltailor` |
| Repository | `DbPilot` |
| Workflow file | `publish.yml` |
| Environment | Empty |
| Scope | Push new packages and package versions |
| Glob pattern | `JainilTailor.DbPilot` |

Each run proves to nuget.org which repository and workflow it is, and gets a key that lasts one hour. If the workflow file is renamed, or the repository moves, the policy must be changed to match, or signing in fails and nothing is published.
