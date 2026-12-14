# Changelog

## 0.2.1 - 2026-12-14

- Reference-count non-GameObject assets inside `UnityResourceSystem` so disposing one
  `ResourceHandle` does not call `Resources.UnloadAsset` while overlapping handles
  (e.g. polyphonic SFX via `AudioSystem`) still reference the same asset.
- Guard `HasAsset` from unloading assets that currently hold active references.
- Clear reference counts in `OnShutdown` and add unit tests for overlapping handle release.

## 0.2.0 - 2026-10-19

- Add StartPreDownloads(tags), PausePreDownloads(exceptTags), and ResumePreDownloads()
  to IResourceSystem; custom implementations must implement the new contract.
- Keep ordinary tag downloads as the readiness API and ResourceScope unchanged.
- UnityResourceSystem implements the commands as no-ops because Resources assets
  do not require network downloads.
- Update resource and dependent UI/Scene test implementations for the interface.
