# Map Builder prefab gallery

**Open → Browse Online** reads [catalog.json](catalog.json) from this repository's public main
branch. Each entry links to one data-only ZIP made with **Package Prefab**.
Players can also install the same file with **Open → Install ZIP**.

For a small catalog, a publisher can put a ZIP under `prefab-gallery/downloads/` and use a
relative link like `downloads/switchyard-v1.0.0.zip`. Use a new filename for each version.
A [GitHub release asset](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)
also works and keeps ZIP revisions out of the repository's Git history. Authors may host
their own public release assets. The catalog and archives can share this repository.

Each catalog entry uses these fields.

| Field | Value |
| --- | --- |
| `stationId` | Exact station GUID from the packaged prefab. Keep it stable between versions. |
| `name`, `author`, `description` | Displayed in the browser. |
| `version` | Dotted version of the prefab ZIP. |
| `gameBuild`, `minMapBuilder` | Game build the prefab was authored on (informational) and minimum Map Builder version required to install. |
| `download` | Relative path in the gallery or a public GitHub HTTPS download URL. |
| `sha256` | Hex SHA-256 of the exact ZIP. Map Builder verifies it before installing. |
| `screenshot` | Optional relative path or public GitHub HTTPS link to a preview within the [photo limits](../docs/station-prefabs.md). |

List one version per station ID. The listing and ZIP must agree on that ID.
Use a station's Discord post for discussion and link it to the public download.
