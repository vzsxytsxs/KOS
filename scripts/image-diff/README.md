# Image diff (how data/image was measured)

Developer tools, run once for Phase 4 item 6 (docs/image-components.md). They compare two built bases and turn the old NTLite preset's
tweaks into real keys and values:

1. `diff-images.ps1` (administrator; run it from a process that can `reg load`): mounts both install.wim and boot.wim read-only and writes
   the lists and reg exports. The two base folders and the output folder are at its top.
2. `compare.ps1`: set differences of the lists, the registry values only one side has, and each preset tweak matched to its values
   (`report\tweaks-map.txt`).
3. `gen-registry.ps1`: writes `data\image\registry.json` from that map (boot.wim copies and WinPE paths left out; the Defender values
   marked for `defender=removed`; the services and what NTLite's first-sign-in scripts wrote added by hand).

Nothing they write goes into the repository except `registry.json`; their output folders are outside it.
