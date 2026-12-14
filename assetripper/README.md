# Local game asset exports

Export assets from your own game installation. Git ignores generated files in this directory.

## UnityPy exports

The exporter and scene reader live in the sibling YourBuddy checkout. See the UnityPy exports
section of `assetripper/README.md` in that checkout for scene inspection and commands to extract
textures, the English text table, and static models. Keep exports for different game builds in
separate subdirectories.

## Existing AssetRipper exports

Older exports can be stored under `assetripper/unity/` or `assetripper/primary/`. The YourBuddy
checkout documents how to preview and clean up those exports.
