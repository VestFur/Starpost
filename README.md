# 群星驿站 · Starpost

**[下载 3.4.0 预览版 3 · Windows x64](https://github.com/VestFur/Starpost/releases/download/v3.4.0-preview.3/Starpost-3.4.0-setup3-win-x64.msi)**　[发布说明与 SHA-256 校验值](https://github.com/VestFur/Starpost/releases/tag/v3.4.0-preview.3)

群星驿站是面向 Windows 的 Minecraft Java 版启动器，使用 C# 与 WPF 编写，运行于 .NET Framework 4.8。当前 `main` 分支对应 3.4.0 源码。

一级导航为「开始游戏」「下载」「多人联机」「设置」，右上角是账户入口。新建实例、导入整合包和添加模组位于「下载」；社区账号、群星足迹与使用说明位于「设置」→「关于」。

预览版安装包使用自签身份。Windows 可能提示发布者不受信任；请核对下载来源与 SHA-256 校验值，不要导入根证书或关闭系统防护。安装包只安装程序，不覆盖已有游戏实例、世界和存档。

## 构建环境与命令

- Windows 10 或 11 x64
- .NET Framework 4.8（包含 C# 编译器）
- Windows PowerShell 5.1（用于打包 MSI）
- Python 3.9 或更高版本

在仓库根目录执行：

```powershell
python -IB -X utf8 Build.py
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Installer\BuildMsi.ps1 -Source .\portable -Target .\dist\Starpost-3.4.0-win-x64.msi
```

第一条命令生成 `portable/` 便携目录与 `Starpost-3.4.0-win-x64.zip`；第二条生成当前账户安装的 MSI。重新构建前请保存或删除旧输出，`Build.py` 不会覆盖已有的 ZIP 或 MSI。MSI 构建脚本接受 `-ProductVersion`、`-ProductCode` 与 `-UpgradeMax` 参数，默认产品版本为 3.4.2。

构建默认写入空的应用 ID。需要使用内嵌微软登录的发行者，应先将已获准用于 Minecraft 服务的公共应用 ID 传入：

```powershell
python -IB -X utf8 Build.py --approved-client-id <公共应用 GUID>
```

应用 ID 不是密钥。公共客户端流（设备码登录）需要在 Microsoft Entra 应用注册中开启；开启前登录请求会失败，离线角色与正版启动器接力仍可使用。

## 测试

```powershell
python -IB -X utf8 Tests\Run340.py
```

测试使用临时合成目录，不启动游戏、不访问账号。通过时输出末尾为 `Total 83`，并把结果与页面截图写入 `Tests/Check340.txt` 和 `Tests/Visual/`。

## 目录

- `Build.py`：编译 WPF 程序、写入内置资源并生成便携 ZIP。
- `Installer/BuildMsi.ps1`：用 Windows Installer 与 MakeCab 生成当前账户 MSI。
- `UI/`：窗口、页面、导航、实例列表、服务器与设置页面及 XAML 样式。
- `Auth/`：微软设备码登录与 Xbox / Minecraft 服务换取。
- `Engine/`：游戏、加载器、Java 运行库与实例启动。
- `Library/`：实例资料、导入、设置与服务器桥接。
- `Servers/`：服务器清单、频道校验与本机服务器列表。
- `Mods/`：Modrinth 查询与客户端模组。
- `Community/`：社区账号与展示角色接口。
- `client/`：内置清单与整合包索引，不含游戏本体或模组二进制。
- `Tests/`：离线 WPF 测试与截图输出目录。
- `先读.txt`：随安装包提供的简要使用说明。

## 数据与边界

游戏数据默认保存在 `%LOCALAPPDATA%\Starpost-Local-330`，启动器设置与登录缓存保存在本机账户目录。切换游戏位置不会移动旧目录。

本仓库不包含签名证书或私钥、访问令牌、游戏本体、Java 运行时、模组 JAR、YSM 模型或服务器运行数据。清单中的第三方资源由对应来源提供，受各自条款约束。

## 鸣谢与许可

感谢 Fabric、Modrinth、BMCLAPI 与各模组作者。MIT 许可适用于本项目自有代码，见 `LICENSE`。第三方软件、商标与素材归各自权利人所有；群星驿站是独立项目，与 Mojang 和 Microsoft 无隶属关系，也未获得其官方背书。
