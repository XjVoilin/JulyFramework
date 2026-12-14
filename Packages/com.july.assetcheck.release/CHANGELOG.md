# Changelog

## 0.1.0 - 2026-12-14

- Split YooAsset / July Release bundle analysis (`BundleAnalysisPanel`, `.report` & `.sizes.json` analysis, history archive/comparison, and isolated analysis AB build) from `com.july.assetcheck` into an optional adapter package `com.july.assetcheck.release`.
- Register the "打包分析" tab automatically via `AssetCheckWindow.RegisterToolPage` (`BundleAnalysisToolPageRegistration`).
