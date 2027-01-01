# 群星驿站 · Starpost

**[下载 3.5.1 安装程序 · Windows x64](https://github.com/VestFur/Starpost/releases/download/v3.5.1/Starpost-Setup-3.5.1-win-x64.exe)**　[发布说明、MSI、便携包与 SHA-256 校验值](https://github.com/VestFur/Starpost/releases/tag/v3.5.1)

群星驿站是面向 Windows 的 Minecraft Java 版启动器，使用 C# 与 WPF 编写，运行于 .NET Framework 4.8。当前 `main` 分支对应 3.5.1 源码。

3.5.0 对启动器与安装程序做了统一改版：首页突出当前版本与启动操作，账户入口整理为顶部的个人空间；版本管理分为概览、启动设置、模组、导出与版本数据；在线选取与本地导入分开呈现；任务在右侧非模态面板中显示真实进度；安装程序采用普通分步向导，已有安装可在一屏中修复、更新或卸载。原有版本、账户、整合包、服务器清单与世界管理能力继续保留。

更新功能默认在启动时读取已配置的签名清单，发现新版本后在后台下载并校验；安装前由用户确认，不静默安装。生产更新源为 `updates/stable.json`，清单由 RSA-3072 私钥签名，下载包须同时通过大小、SHA-256、Windows Authenticode 完整性与证书指纹核对。未配置更新源、检查超时或校验失败时保留当前版本，并在设置中说明原因。3.5.0 出厂包没有内置更新源，需先安装 3.5.1；从本版起，后续版本可经真实更新通道获取。

一级导航为「开始游戏」「下载」「多人联机」「设置」。右上角进入账户空间，可切换微软正版、离线角色与第三方账户；社区账号、群星足迹与使用说明位于「设置」→「关于」。服务器清单导入仅添加或更新服务器条目，不会立即下载内容或改动已有版本。

多人联机只需填写服务器地址：保存后自动通过标准 Minecraft Server List Ping（支持 SRV）读取服务器名称、版本、人数与延迟，并读取状态响应中的 `starpost:manifest`。清单验证 RSA-3072 签名、发布时间、序号、`r2-all` 发布号与内容索引后，自动展示可选项目并进入确认流程；按服务器编号缓存。清单缺失、无效或未提供时，保留已有手动来源或按原版同步；序号回退与坏签名会被拒绝，不覆盖已有来源。该随服清单仅决定同步内容，不更新启动器程序。`starpost.manifest/3` 还会同步确认过的配置、资源包、光影包与脚本，按类别分组展示；本地已修改项默认不选，覆盖前备份，不自动删除或启用资源与光影。

安装程序与 MSI 使用自签代码签名证书（CN=Starpost Private Build）。未预置该证书的系统可能提示发布者不受信任；请核对下载来源与 SHA-256 校验值，不要关闭系统防护。更新下载除清单验签外还固定核对发布证书指纹。安装程序只写入程序文件与所选快捷方式，不覆盖已有游戏版本、世界、存档、登录缓存或游戏数据目录；卸载同样保留这些数据。

## 构建环境与命令

- Windows 10 或 11 x64
- .NET Framework 4.8（包含 C# 编译器）
- Windows PowerShell 5.1（用于生成 MSI）
- Python 3.9 或更高版本

在仓库根目录执行；请先让分发目录、ZIP 与 MSI 处于不存在状态，构建脚本不会覆盖已有成品：

```powershell
python -IB -X utf8 Build.py
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Installer\BuildMsi.ps1 -Source .\portable -Target .\dist\Starpost-3.5.1-win-x64.msi
python -IB -X utf8 .\Installer\build_wizard.py .\dist\Starpost-3.5.1-win-x64.msi .\dist\Starpost-Setup-3.5.1-win-x64.exe
```

第一条命令编译启动器并生成 `portable/` 与 `Starpost-3.5.1-win-x64.zip`；第二条从 `portable/` 的六个载荷生成当前账户 MSI；第三条把同一 MSI 嵌入普通安装向导。发布包默认产品代码为 `{F31D771F-4484-418B-AC5B-8A7C13A852F6}`，沿用升级代码 `{7B2E4F1A-3C6D-4E8B-9A1F-2D5C8B0E6F33}`，可从 3.4.0–3.5.0 升级并保留游戏数据。MSI 脚本另提供 `-ProductVersion`、`-ProductCode`、`-UpgradeMax`、`-RegistryKey` 与 `-TestIsolation` 参数；隔离测试必须同时更换安装位置与数据目录，不复用正式产品身份。

构建默认写入空的应用 ID。需要使用内嵌微软登录时，先将已获准用于 Minecraft 服务的公共应用 ID 传入构建命令：

```powershell
python -IB -X utf8 Build.py --approved-client-id <公共应用 GUID>
```

应用 ID 不是密钥。公共客户端流（设备码登录）需要在 Microsoft Entra 应用注册中开启；未开启时界面如实显示正版登录尚未启用，离线角色与正版启动器接力仍可使用。

## 测试

测试均为离线检查，使用临时合成目录、离屏 WPF 与本机回环模拟服务，不启动游戏、不访问账号或真实发布源。在 `Tests/` 下依次运行下列 16 个 `Run*.py` 脚本，最终源码快照共 1781 项断言通过：

| 脚本 | 项数 | 覆盖范围 |
| --- | ---: | --- |
| `Run340.py` | 227 | 主窗口、版本目录、启动设置、模组、整合包与存档等既有功能 |
| `Run343Wizard.py` | 105 | 版本目录分类、禁用原因与加载器兼容 |
| `Run343Settings.py` | 159 | 全局与版本启动设置、主题及英文界面 |
| `Run343Selection.py` | 57 | 多人清单筛选、选择、核对与取消 |
| `Run343Manage.py` | 35 | 版本管理页、模组与数据区域 |
| `Run350.py` | 118 | 3.5.0 账户、首页、下载、管理、设置、清单与任务中心 |
| `RunContentUI.py` | 115 | 内容与界面交互 |
| `RunFeatures.py` | 42 | 下载缓存、版本与存档保护 |
| `RunPack.py` | 31 | 整合包处理 |
| `RunDiagnostics.py` | 99 | 崩溃诊断与脱敏 |
| `RunAppUpdates.py` | 129 | 应用下载与更新、生产配置校验、签名信任与来源约束 |
| `RunUpdatesUI.py` | 77 | 自动与手动检查、后台下载、磁盘缓存、失败重试、取消与更新界面 |
| `RunManifest350.py` | 65 | 随服清单 v1/v2/v3 验签、68/128 项解析、只填地址自动发现与界面文案 |
| `RunContentSync.py` | 334 | 内容索引校验、差异计算、下载校验、备份、原子写入与失败隔离 |
| `RunContentSyncUI.py` | 85 | 内容同步分组确认、本地修改保护、取消与中英切换 |
| `RunSecurity.py` | 103 | 验签、路径与账户安全边界 |

示例：`python -IB -X utf8 Tests\Run350.py`。测试会把结果写入 `Tests/Check*.txt` 和 `Tests/Visual/`；这些生成文件与截图不进入源码提交。

## 目录

- `Build.py`：编译 WPF 程序、写入内置资源、生成便携 ZIP；新增 `UI/*.cs` 需列入 `SOURCES`。
- `Installer/`：普通安装向导源码、MSI 数据库生成脚本与安装程序打包入口。
- `UI/`：窗口、页面、导航、版本列表、服务器、设置、主题、控件样式及 XAML。
- `Auth/`：微软设备码登录与 Xbox / Minecraft 服务换取。
- `Engine/`：游戏、加载器、Java 运行环境、版本启动、诊断、备份、下载与更新。
- `Library/`：版本资料、导入、设置与服务器桥接。
- `Servers/`：服务器清单、随服清单验签与缓存、频道校验与本机服务器列表。
- `Servers/ContentSync.cs`：`starpost.content/1` 内容索引校验、分类差异、备份与原子应用。
- `updates/stable.json`：生产自动更新签名清单，指向 GitHub Releases 中的安装程序。
- `Mods/`：Modrinth 查询与客户端模组。
- `Community/`：社区账号与展示角色接口。
- `client/`：内置清单与整合包索引，不含游戏本体或模组二进制。
- `Tests/`：离线测试。
- `先读.txt`：随安装包提供的简要使用说明。

## 数据与边界

游戏数据默认保存在 `%LOCALAPPDATA%\Starpost-Local-330`，启动器设置与登录缓存保存在本机账户目录。切换游戏位置不会移动旧目录；升级或卸载不会删除游戏数据、存档与登录缓存。

本仓库不包含签名证书或私钥、访问令牌、游戏本体、Java 运行时、模组 JAR、YSM 模型或服务器运行数据。清单中的第三方资源由对应来源提供，受各自条款约束。

## 鸣谢与许可

感谢 Fabric、Modrinth、BMCLAPI 与各模组作者。MIT 许可适用于本项目自有代码，见 `LICENSE`。第三方软件、商标与素材归各自权利人所有；群星驿站是独立项目，与 Mojang 和 Microsoft 无隶属关系，也未获得其官方背书。
