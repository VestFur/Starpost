# Installer/Msix — MSIX 隔离原型素材

本目录是 **MSIX 隔离原型（P0）** 的清单模板、图标与资产生成脚本，不是生产发布素材。
配套构建脚本是 `../BuildMsix.ps1`；构建/安装证据与完整报告在交付目录 `团队/msix/`。

## 文件

- `AppxManifest.template.xml`：`packagedClassicApp` / `mediumIL` / `runFullTrust` 清单模板，含 `rescap:unvirtualizedResources`、desktop6 关闭文件与注册表写虚拟化（不使用 `virtualization:` 命名空间）、`.mrpack` fileTypeAssociation、`startupTask`（默认 `Enabled=false`）。
- `Starpost.appinstaller.template.xml`：App Installer 2021 schema 模板，含 `OnLaunch`、`AutomaticBackgroundTask`、`ForceUpdateFromAnyVersion=false`。
- `make_assets.py`：用 Pillow 从 `assets/Star-large.png`（256x256）生成 `Assets/` 下 6 张 PNG（StoreLogo 50x50、Square44x44Logo 44x44、Square150x150Logo 150x150、Square310x310Logo 310x310、Wide310x150Logo 310x150、SplashScreen 620x300；深色底 #0B1730）。
- `Assets/*.png`：已生成的 6 张图标（已随本次原型提交）。

## 模板占位符

AppxManifest：`__IDENTITY_NAME__`、`__PUBLISHER__`、`__VERSION__`、`__DISPLAY_NAME__`、`__PUBLISHER_DISPLAY_NAME__`。
Starpost.appinstaller：`__IDENTITY_NAME__`、`__PUBLISHER__`、`__VERSION__`、`__APPINSTALLER_URI__`、`__MSIX_URI__`。

## 构建

要求：Windows PowerShell 5.1；Windows SDK（自动探测最高版本 x64 目录，本次实测 10.0.19041.0）；准备解压好的 Starpost 便携载荷目录与代码签名证书。示例：

```powershell
$pw = Get-Content -LiteralPath '<team>\msix\test-only\cert-password.txt' -Raw
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Installer\BuildMsix.ps1 `
  -PayloadDir '<extracted-portable-payload>' `
  -OutputDir '<output-dir>' `
  -CertificatePfx '<test-only\StarpostMsixTest.pfx>' `
  -CertificatePassword $pw `
  -AllowUntrustedSigner -Force
```

- `-AllowUntrustedSigner` 仅用于隔离测试：证书链尚未受信时仍继续构建并记录去验证失败；生产构建不得使用。
- `-NoSign` 可生成未签名包，仅用于检查，不能安装。
- 输出的 `<PackageName>.build.json`（schema `starpost.msix.isolation.build/1`）、`build.log`、`manifest-validation.txt`、`payload-files.txt`、`package-entries.txt`、`package-verify.txt`、`signature-verify.txt` 会记录构建输入/校验结果。
- `makeappx validate` 子命令在 SDK 10.0.19041.0 不存在；`pack` 不传 `/nv`（保留语义校验），并加做解包回环 SHA-256 比对。

## 边界

- 默认身份 `Starpost.Isolation.Prototype`、发布者 `CN=Starpost MSIX Test` 与测试证书均为一次性隔离原型，禁止用于公开发布；生产需受信任代码签名证书、稳定 Publisher Subject 与真实 HTTPS `.appinstaller` 地址。
- 本脚本不信任证书、不安装包、不上传、不修改运行时源码/真实 Starpost 安装或数据。
- 运行时模式检测、禁打包模式自更新、StartupTask API、数据根/旧 MSI 检出等属于 P4，尚未在本次实现（见 `团队/msix/REPORT.md`）。
