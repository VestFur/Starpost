# 群星驿站 · Starpost

**[下载 3.4.0 预览版 2 · Windows x64](https://github.com/VestFur/Starpost/releases/download/v3.4.0-preview.2/Starpost-3.4.0-setup2-win-x64.msi)**　[安装说明与 SHA-256 校验值](https://github.com/VestFur/Starpost/releases/tag/v3.4.0-preview.2)

双击 MSI 可选择启动器安装目录。已安装上一版也可以直接运行新版安装包，游戏库和存档留在原处。打开「游戏库」可以新建或导入自己的实例，也可以在「服务器」查看整合包，选好模组后同步到游戏库。

预览版使用自签名，Windows 可能提示发布者不受信任。请先核对下载来源和校验值，无需安装根证书。内置微软登录和在线更新通道尚未开放。服务器地址由服主另行提供。

## 公开源码和构建说明 · 2.2.1

以下说明和 GitHub 自动生成的源码压缩包对应 2.2.1。3.4.0 本次仅发布玩家安装包。

给小型 Minecraft Java 生存服使用的 Windows 启动器。先选服务器，再查看服主发布的整合包，核对变化后才开始同步。每个服保留自己的选择。社区里的旅行手札按服分册，地名、日期、留言和可选坐标仅保存在本机。

**2.2.1 · Windows x64**　[玩家说明](玩家说明.txt) · [示例客户端清单](Servers/Examples/client-v2.json) · [MIT 许可](LICENSE)

## 从源代码构建

使用 Windows 10 或 11 x64、.NET Framework 4.8 和 Windows PowerShell 5.1。在仓库根目录运行以下命令。打包使用 Windows 自带的 Windows Installer 和 MakeCab。

```powershell
powershell.exe -NoProfile -File .\Build.ps1 -PublicAssets -Preview
powershell.exe -NoProfile -File .\Package.ps1 -PublicAssets
```

第一条运行窗口与交互检查。第二条构建启动器并把便携 ZIP 和当前用户安装包 MSI 写到 `dist`。只需要便携版时使用 `-PortableOnly`。重新打包之前请把现有输出另行保存。公开版以程序绘制背景和图标，不需要原始美术文件。目前没有 Linux 安装包。

2.2.1 修正了首次读取远程清单时的 TLS 初始化。打包后可运行 `powershell.exe -NoProfile -File .\Tests\Check-ManifestHttps.ps1`，用全新进程从本仓库的固定提交读取示例，校验摘要、模组来源和 5、7、9 项三种选择。此检查需要访问 GitHub，不需要游戏账号。

## 第一次选服

1. 在「服务器」添加游戏地址。服主配置了 Minecraft SRV 记录时，填写不带端口的域名。
2. 选用服主提供的本机清单或 HTTPS 直链。支持 Starpost 清单和受支持的 Modrinth 索引子集。没有清单时可选原版。
3. 检查模组来源、分类、版本、依赖和变更。双端锁定项目和纯客户端必选项目不能取消。自适配根据本机物理内存给出初选，玩家可调整。显卡与光影兼容性仍需实际测试。
4. 确认后同步。模组会在本机执行，请只接受可信服主和来源。遇到个人文件冲突，先检查提示及备份。

示例为 Minecraft Java 26.4.1、Fabric Loader 0.20.1、Java 25。四项双端锁定、一个客户端必选、两个地图推荐、两个可选，共九项可见。它是示例版本，服主在整套适配后再切换。请独立维护服务端锁，勿把服务器的 mods、世界、配置、模型或后台目录公开。

## 登录与隐私

构建会生成空白的应用 ID 和服务器地址。没有配置已获准用于 Minecraft 服务的 Microsoft 应用时，可以浏览、同步和写手札，不能从启动器登录或进服。发布者需自行取得相应许可。不要向仓库提交账号、令牌或客户端密钥。

本仓库不包含游戏、Java 运行时、模组程序、YSM 模型、私人美术或生产环境信息。随附的 `.mrpack` 是下载索引与说明。游戏及依赖由玩家使用软件时按各自来源获取，受各自条款约束。

## 鸣谢与授权

感谢 [Fabric](https://fabricmc.net/)、[Modrinth](https://modrinth.com/)、[BMCLAPI](https://bmclapidoc.bangbang93.com/) 和模组作者。示例清单列出了 Xaero 制作的 [Xaero’s Minimap](https://modrinth.com/mod/xaeros-minimap) 与 [Xaero’s World Map](https://modrinth.com/mod/xaeros-world-map)。其余依赖的项目与版本标识见示例清单。

MIT 许可适用于本项目自有代码。第三方软件、商标和素材归各自权利人所有。群星驿站是独立项目，与 Mojang 和 Microsoft 无隶属关系，也未获得其官方背书。
