# July Asset Check - Release

`com.july.assetcheck` 的 YooAsset / July Release 打包分析扩展包（仅 Editor，无运行时代码）。

安装后会自动向 **JulyGF → 资源管理 → 资源工具** 窗口注册「**打包分析**」页签，提供：
- YooAsset 2.3.x `.report` 与 `<report>.sizes.json` 包体与依赖闭包分析、循环依赖路径与致因定位；
- 入包资源规则检查（复用 `com.july.assetcheck` 的通用资源规则与结果视图，不应用普通扫描范围和忽略名单）与源文件内容查重；
- 独立 AB 分析构建（调用 `July.Release.Editor.ReleaseAssetBundleBuilder.BuildAnalysis`）；
- 多报告历史归档（`July/AssetCheck/BundleReports/`）与基线/目标对比。

纯单机或未使用 YooAsset / `com.july.release` 的项目无需安装本包，仅安装 `com.july.assetcheck` 即可使用资源检查、平台配置复制、字体检查和客户端构建资源大小分析。
