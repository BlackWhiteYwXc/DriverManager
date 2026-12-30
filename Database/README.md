# 驱动管理器 · 软件识别库

启动后首次读取规则时，程序从安装目录下的 Database 文件夹加载 JSON。更新规则后需重开驱动管理器，点击“扫描驱动软件”，再勾选需要的入口。

## WinGet 社区索引

[winget.json](winget.json) 来自 [WinGet 社区源](https://github.com/microsoft/winget-pkgs) 快照 2026.1228.1424.29。共有 129 个产品系列，含 58 个硬件品牌的 88 款软件、41 款第三方工具。141 个原始包 ID 保留在 ids 字段供追溯。包 ID 不能用作本地启动命令。已知的 Windows 应用列表入口（例如 AMD Software）仍可通过原有规则识别。

## 国产外设补充

[domestic.json](domestic.json) 对应上一轮未确认的 23 个品牌。下表列的是本地匹配线索，包含官网名称及用于兼容本地安装的推定别名。各型号、地区版、旧版的安装名称可能不同。官网链接仅供核对产品与下载渠道，扫描时不访问网络，不执行安装程序，也不会自动创建网页入口。

| 品牌 | 识别线索 | 处理方式 | 依据 |
|---|---|---|---|
| ATK | ATK HUB、ATK V HUB | 客户端名称 | [官网](https://desktop.atk.store/) |
| VXE | VXE HUB、VXE R1 | 共用 ATK 入口，保留 VXE 别名 | [官网](https://www.atk.store/products/vxe-dragonfly-r1-series-wireless-mouse) |
| 狼蛛 AULA | AULA Keyboard、AULA Mouse、AULA F75、AULA A HUB、AULA F87、A HUB | 品牌和型号或外设名称 | [官网](https://www.aulacn.com/index/index/webdriver) |
| 达尔优 DAREU | DAREU UniHub、达尔优驱动、DAREU Driver、UniHub | 品牌和型号或外设名称 | [官网](https://cn.dareu.com/drivers/) |
| 雷柏 Rapoo | Rapoo A HUB、雷柏游戏大厅、Rapoo Gaming、RapooGameDev、A HUB | 品牌和型号或外设名称 | [官网](https://rapoo.cn/downloadcenter) |
| 黑爵 AJAZZ | AJAZZ Keyboard、AJAZZ Mouse、黑爵驱动 | 品牌和型号或外设名称 | [官网](https://www.a-jazz.com/h-col-155.html) |
| 珂芝 KZZI | KZZI Keyboard、珂芝驱动 | 品牌和型号或外设名称 | [官网](https://www.kzzi.com/driver/) |
| 腹灵 FL-ESPORTS | FL Esports Driver、腹灵驱动、FL Esports Keyboard | 品牌和型号或外设名称 | [官网](https://www.flesports.com/index.php/home/support/) |
| Keychron | Keychron Engine、Keychron Mouse Software | 客户端名称 | [官网](https://www.keychron.com/pages/learn-more-how-to-use-keychron-mouse-software) |
| NuPhy | NuPhy Console、NuPhy Field Console | 客户端名称 | [官网](https://nuphy.com/pages/nuphy-console) |
| IQUNIX | IQUNIX Software、IQUNIX Driver | 客户端名称 | [官网](https://iqunix.com/pages/iqunix-super-custom-keyboard-kit-user-guide) |
| RK Royal Kludge | RK Keyboard、Royal Kludge、RK Software、RK Gaming | 品牌和型号或外设名称 | [官网](https://rkgamingstore.com/pages/software) |
| 机械师 Machenike | 机械师控制中心、Machenike Control Center、Control Center | 品牌和型号或外设名称 | [官网](https://www.machenike.com/driver/) |
| 北通 BETOP | 北通游戏厅、北通智控平台、北通助手、BEITONG Gaming Hall、BEITONG Game Center | 客户端名称 | [官网](https://www.betop-cn.com/) |
| 谷粒 GuliKit | GuliKit Setup Tool | 官网网页配置，跳过本地扫描 | [官网](https://setup.gulikit.com/) |
| 莱仕达 PXN | PXN SimRacing、PXN Sim Racing Software | 客户端名称 | [官网](https://ca.e-pxn.com/pages/download) |
| 漫步者 Edifier | HECATE Connect Center、HECATE Gaming Center、Edifier Gaming Center、Gaming Center | 客户端名称 | [官网](https://www.edifier.com/int/global/p/gaming-headphones/g2-s) |
| 飞傲 FiiO | FiiO Control Panel、FiiO USB DAC Control Panel、FiiOCpl、FiiOUsbAudioCpl | 托盘控制面板，仅在存在启动入口时识别 | [官网](https://www.fiio.com/newsinfo/64182.html) |
| 绘王 Huion | HuionTablet、Huion Tablet Driver、绘王数位板 | 客户端名称 | [官网](https://support.huion.com/en/support/solutions/articles/44001163588-how-to-install-huion-drivers-on-windows) |
| 高漫 GAOMON | GAOMONTablet、GAOMON Driver、高漫数位板 | 客户端名称 | [官网](https://support.gaomon.net/support/solutions/articles/44002671555) |
| 达摩鲨 Darmoshark | Darmoshark Mouse、达摩鲨鼠标驱动 | 品牌和型号或外设名称 | [官网](https://darmoshark.com/pages/mouse) |
| 万灵 WLMOUSE | WLMOUSE Software、WLMOUSE Driver、万灵竞记驱动 | 品牌和型号或外设名称 | [官网](https://chn.wlmouse.com/down.html) |
| LAMZU | LAMZU Mouse、LAMZU Driver | 品牌和型号或外设名称 | [官网](https://lamzu.com/pages/download) |

## 规则说明

- name 和 aliases 用于匹配软件名、快捷方式、EXE 文件名与文件说明等。忽略大小写和空格、连接符等格式差异。带 guard 的通用名优先要求厂商线索，guardedAliases 必须结合发布者或路径。publishers 是匹配提示，不是签名认证。
- models 仅用于带品牌前缀的设备型号或类别。不同厂商的同名控制中心不应只按通用名匹配。webOnly 为 true 时忽略本地扫描。
- 扫描优先保留可启动入口，排除常见后台服务、安装器、固件和更新工具。扫描时不实际启动候选软件，无法保证每个条目都能显示设置窗口。未收录的本地控制软件可手动添加。
- 厂商信息用于新发现的候选；不强制改写用户已确认的厂商与硬件类别。
