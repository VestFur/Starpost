# 群星驿站 · Starpost 3.7.0

Windows x64、.NET Framework 4.8、WPF。安装前备份配置和游戏数据。已有用户用同一安装范围运行安装向导并确认原路径。安装向导与 MSI 使用自签代码签名证书，便携 ZIP 用 SHA-256 核对。

- 游戏库、下载页与多人联机的耗时操作统一进入任务中心：同一时间运行一个任务，其余顺序排队；分组显示等待确认、进行中、排队中、已完成与失败或取消，可取消、重试或清除已完成。新建版本、下载与同步在后台进行时，版本库和其他页面仍可操作；任务记录仅保留在本次运行。
- 游戏库左侧切换版本，右侧进入安装、启动与六类管理。选中一批文件后按当前结果处理，Esc 优先退出浮层或选择模式。截图和存档可回收，恢复备份默认新建副本。
- 右上账户支持离线角色、微软与第三方入口。离线皮肤保存在本机并用于启动器预览。微软登录需要已有获准应用配置。
- 设置提供全局默认值，版本设置可单独覆盖。内存建议按启用的模组估算，手填值单独保留。
- 下载页可从版本目录进入加载器向导，也可打开整合包、模组、本地导入和内容中心。游戏内启用顺序以游戏为准。
- 启动器更新与随服内容同步沿用 3.5.1 的两个独立签名通道。自动检查默认开启，保留已有偏好，安装前需确认。手动入口位于设置 → 安装与更新。3.5.0 需要手动升级。
- 多人联机可以只填服务器地址。保存后读取状态和随服清单，按服务器编号缓存并校验签名、序号和时间。确认同步才写入实例。手动来源与无清单路径仍可用。3.6.1 起，本群条目按服务器地址读取随服签名清单，离线回退同地址缓存，同步成功后更新当前版本。

## 构建环境与命令

- Windows 10 或 11 x64
- .NET Framework 4.8（包含 C# 编译器）
- Windows PowerShell 5.1（用于生成 MSI）
- Python 3.9 或更高版本

在仓库根目录执行；请先让分发目录、ZIP 与 MSI 处于不存在状态，构建脚本不会覆盖已有成品：

```powershell
python -IB -X utf8 Build.py
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Installer\BuildMsi.ps1 -Source .\portable -Target .\dist\Starpost-3.7.0-win-x64.msi
python -IB -X utf8 .\Installer\build_wizard.py .\dist\Starpost-3.7.0-win-x64.msi .\dist\Starpost-Setup-3.7.0-win-x64.exe
```

第一条命令编译启动器并生成 `portable/` 与 `Starpost-3.7.0-win-x64.zip`；第二条从 `portable/` 的六个载荷生成当前账户 MSI；第三条把同一 MSI 嵌入普通安装向导。发布包默认产品代码为 `{7FC94583-940A-4536-A62A-55EB127939D6}`，沿用升级代码 `{7B2E4F1A-3C6D-4E8B-9A1F-2D5C8B0E6F33}`，可从 3.4.0–3.6.1 升级并保留游戏数据。MSI 脚本另提供 `-ProductVersion`、`-ProductCode`、`-UpgradeMax`、`-RegistryKey` 与 `-TestIsolation` 参数；隔离测试必须同时更换安装位置与数据目录，不复用正式产品身份。

构建默认写入空的应用 ID。需要使用内嵌微软登录时，先将已获准用于 Minecraft 服务的公共应用 ID 传入构建命令：

```powershell
python -IB -X utf8 Build.py --approved-client-id <公共应用 GUID>
```

应用 ID 不是密钥。公共客户端流（设备码登录）需要在 Microsoft Entra 应用注册中开启；未开启时界面如实显示正版登录尚未启用，离线角色与正版启动器接力仍可使用。

## 验证

本地构建命令生成未签名包，不能用于替换稳定更新。正式交付先签 MSI，再将该 MSI 嵌入向导并签署 EXE。生产清单须用现有发布签名流程制作，单独核验安装包摘要、大小与证书指纹。不得把签名材料加入源码。

Tests 包含历史回归及回环测试。旧界面脚本对导航结构和按钮文案有硬编码，改版以当前实窗操作为准。自动化应指定独立的 STARPOST_TEST_HOME 与临时目录，勿指向现役。运行前检查脚本输出目录和证书测试要求。`Installer/BuildMsix.ps1` 用于在隔离条件构建 MSIX 原型，仅配合测试证书，不是可公开分发的生产安装包；打包运行时模式、StartupTask 与更新托管说明见 `Installer/Msix/README.md`。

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
