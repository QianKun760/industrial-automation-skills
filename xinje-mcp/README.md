# xinje-automation-mcp

**Zero-GUI Headless MCP Suite + AI Skill + CLI for Xinje PLC (`XDPPro`) & TouchWin HMI (`.txp`)**

无需启动图形界面、无需模拟键鼠点击，让 AI Agent（Antigravity、Claude Code、Codex、Cursor 等）端到端生成、修改、交叉编译并校验可直接打开下载的 **信捷 PLC 工程（`.xdp`：多分支梯形图 / C 语言 / IEC 61131-3 ST）** 与 **TouchWin 触摸屏工程（`.txp`：TD / TG / TM / TH 多画面与拼音输入）**。

---

## 核心特性

- **100% 零界面无头运行（Zero-GUI Headless）**：
  - PLC 侧通过受控隔离工作进程挂载本机编译内核，全程无窗体弹出（`MainWindowHandle == 0`），直接调用信捷原厂 `STToC` / `IEC_POU_Translater` 与 `arm-none-eabi-gcc` 进行真实交叉编译。
  - HMI 侧原生构造 TouchWin `v2.E.10 (0x78)` 簇链容器与控件树（`payload_sum32` / `tree_chk` / `stream_chk` 三重校验和严格封装），无需开启 `TWinEx.exe`。
- **BYOI（Bring Your Own Installation）合法合规开源架构**：
  - 仓库**零捆绑任何厂商闭源二进制文件（`.dll` / `.exe`）**、**零外部 NuGet 依赖**，支持纯 `.NET 8.0 SDK` 离线编译；运行时自动发现用户本机已安装的官方 `XDPPro` 与 `TouchWin` 环境。
- **全语言 + 全拓扑 PLC 工程支持（`xinje-xdppro`）**：
  - 支持 `XD/XDM/XDC/XDH/XL/XG` 等 555 款信捷机型自动识别（如 `XDH-60T4-E -> XDH-60T4`）。
  - 支持用户结构体（`STRUCT`）、全局变量表与硬件掉电保持区（`RETAIN` / `HD` 显式映射与匿名自动分配）、`Function_C` / `FunctionBlock_C`、`Function_ST` / `FunctionBlock_ST`（含行列级中文诊断），以及支持 `OR`/`ORB`/`ANB`/`MPS`/`MRD`/`MPP`/`TMR` 的多分支图形梯形图。
- **全控件 TouchWin TD/TG 触摸屏支持（`xinje-touchwin`）**：
  - 自动读取本机全部 61 款面板模板，内置物理 `TD` 系列（`TD465`/`TD765`/`TD865`/`TD10`）到 TouchWin `TG60` 模板的映射。
  - 支持同时配置串口 `xinje_xd`（`COM1 PLC口`）与以太网 `xinje_xd_modbustcp`（Modbus TCP）及 9 级密码权限体系，提供 13 类声明式控件（矩形/卡片/直线/椭圆/标签、16/32 位数值显示与范围校验输入、GBK 拼音中文+ASCII 字符串显示与输入、单写/多写宏按钮、位按钮、位指示灯、多状态动态文本、画面跳转）。

---

## 工具形式与架构

```text
AI Agent (Antigravity / Claude Code / Codex / Cursor)
 ├── MCP Server 1: xinje-xdppro (14 Tools, stdio JSON-RPC 2.0 + CLI)
 │     └── XinjeXdp.Worker (net48 x86 isolated domain -> local XDPPro + arm-none-eabi-gcc)
 ├── MCP Server 2: xinje-touchwin (9 Tools, stdio JSON-RPC 2.0 + CLI)
 │     └── TxpContainer + WidgetBuilder (net8.0 -> local TouchWin panel INI & blank templates)
 └── Agent Skill: skills/xinje-automation/SKILL.md
```

---

## 环境要求与快速构建

1. **系统环境**：Windows 10 / 11（64 位）
2. **正版编程软件**（本机安装即可，支持自动路径发现）：
   - 信捷 PLC 编程工具软件 `XDPPro`（已验证 `3.8.2`）
   - 信捷触摸屏编辑工具 `TouchWin`（已验证 `v2.E.10`）
3. **开发工具**：`.NET 8.0 SDK`（含 `.NET Framework 4.8` 目标构建支持）

```powershell
# 克隆后一键离线编译全套（PLC Worker + PLC MCP + HMI MCP）
git clone https://github.com/jkdodin2003/xinje-automation-mcp.git
cd xinje-automation-mcp
dotnet build XinjeAutomationMcp.sln -c Release
```

---

## MCP 客户端配置示例（`mcp_config.json`）

可通过环境变量 `XDPPRO_DIR` / `TOUCHWIN_DIR` 显式指定本机安装路径，未设置时程序也会自动扫描注册表及常见盘符安装目录：

```json
{
  "mcpServers": {
    "xinje-xdppro": {
      "command": "<path-to-repo>\\src\\XinjeXdp.McpServer\\bin\\Release\\net8.0\\xinje-xdppro-mcp.exe",
      "args": ["serve"],
      "env": {
        "XDPPRO_DIR": "<path-to-XDPPro>"
      }
    },
    "xinje-touchwin": {
      "command": "<path-to-repo>\\src\\XinjeTouchWin.McpServer\\bin\\Release\\net8.0\\xinje-touchwin-mcp.exe",
      "args": ["serve"],
      "env": {
        "TOUCHWIN_DIR": "<path-to-TouchWin>"
      }
    }
  }
}
```

### 终端 CLI 快速验证

```powershell
# 1. 环境与编译器自检
.\src\XinjeXdp.McpServer\bin\Release\net8.0\xinje-xdppro-mcp.exe cli xdp_doctor
.\src\XinjeTouchWin.McpServer\bin\Release\net8.0\xinje-touchwin-mcp.exe cli tw_doctor

# 2. 一键无界面构建并校验实战示例工程
.\src\XinjeXdp.McpServer\bin\Release\net8.0\xinje-xdppro-mcp.exe cli xdp_build_project "@examples/fountain_control/build_spec.json"
.\src\XinjeXdp.McpServer\bin\Release\net8.0\xinje-xdppro-mcp.exe cli xdp_build_project "@examples/warehouse_management/build_spec.json"
.\src\XinjeTouchWin.McpServer\bin\Release\net8.0\xinje-touchwin-mcp.exe cli tw_build_project "@examples/warehouse_management_hmi/build_spec.json"
```

---

## 全部 MCP 工具清单（共 23 个工具）

### 1. PLC 工具集（`xinje-xdppro`，14 个工具）

| 工具名 | 功能说明 |
| :--- | :--- |
| `xdp_doctor` | 检查本机 `XDPPro` 版本、零界面工作进程、指令集（607）、机型库（555）及 ARM GCC 状态 |
| `xdp_list_models` | 检索信捷 PLC 机型并自动归一化后缀，返回 CPU 架构与 `D`/`HD`/`M`/`X`/`Y` 资源范围 |
| `xdp_create_project` | 无界面新建指定机型的 `.xdp` 空白工程 |
| `xdp_inspect_project` | 无界面打开 `.xdp` 解析机型、结构体、全局变量表、POU、主梯形图与软元件注释 |
| `xdp_upsert_structs` | 新增或更新 IEC 用户结构体（`STRUCT`） |
| `xdp_upsert_global_vars` | 新增或更新全局变量（支持 `keep: true` 掉电保持、`AT &HD` 映射与功能块实例） |
| `xdp_upsert_c_pou` | 新增或更新 C 语言函数 / 功能块并调用 `arm-none-eabi-gcc` 交叉编译诊断 |
| `xdp_upsert_st_pou` | 新增或更新 IEC 61131-3 `ST` 函数 / 功能块并执行 `STToC` + `ARM GCC` 双级编译 |
| `xdp_delete_pou` | 按名称删除用户 POU |
| `xdp_read_ladder_il` | 读取主程序图形梯形图为指令表（IL）及网格坐标 |
| `xdp_write_ladder_il` | 将多分支信捷指令表原生布局写入主程序图形梯形图（含 `OR`/`ORB`/`ANB`/`MPS`/`MPP`/`TMR`） |
| `xdp_set_comments` | 批量写入软元件中文注释 |
| `xdp_compile_project` | 执行全量规则检查、全部 C/ST POU 交叉编译及梯形图拓扑检查 |
| `xdp_build_project` | 声明式一键全流程建包（创建 → 结构体 → 全局变量 → C/ST → 梯形图 → 注释 → 复开校验） |

### 2. TouchWin HMI 工具集（`xinje-touchwin`，9 个工具）

| 工具名 | 功能说明 |
| :--- | :--- |
| `tw_doctor` | 检查本机 `TouchWin` 安装目录、面板模板库及 `xinje_xd` / `xinje_xd_modbustcp` 驱动 |
| `tw_list_panels` | 列出支持的面板型号、分辨率、网络能力与 `TD -> TG60` 映射关系 |
| `tw_create_project` | 无界面新建 `.txp` 工程，配置串口/以太网 PLC 驱动及 9 级密码表 |
| `tw_inspect_project` | 解析 `.txp` 三层校验和、通讯配置、密码设置、画面列表及绑定 PLC 寄存器 |
| `tw_upsert_screen` | 新增或更新用户画面（`1..59999`）并可批量添加控件 |
| `tw_delete_screen` | 删除指定用户画面 |
| `tw_add_widgets` | 向指定画面批量添加声明式工业控件（13 种控件类型） |
| `tw_verify_project` | 对全部用户/系统画面与弹窗键盘执行三层校验和、DFS 引用边界及往返重序列化校验 |
| `tw_build_project` | 声明式一键生成多画面 `.txp` 工程并自动执行全字节深度校验 |

---

## 配套实战示例工程（`examples/`）

| 示例工程 | 覆盖技术点 | 文件 |
| :--- | :--- | :--- |
| **仓库借用/交接管理系统（PLC C 语言）** | `STRUCT` 严格 16 位字边界对齐、`HD` 掉电保持（在借 10 条拒借 / 交接 20 条环形覆盖 / 库存 32 种新录入）、GBK 字节级中文安全检索、访问者与管理员权限控制 | [`examples/warehouse_management/`](examples/warehouse_management/) |
| **仓库管理系统（TouchWin TD765 HMI）** | `TD765 (TG60\TG765 800×480)` 五大画面（374 控件）、拼音中文+ASCII 输入、一键带出、全字段模糊检索、PLC+屏双重密码锁；同时提供串口版与网口版 | [`examples/warehouse_management_hmi/`](examples/warehouse_management_hmi/) |
| **喷泉 A/B/C 三组喷头循环控制（纯梯形图）** | 上升沿启保停自锁、`ORB` 双分支输出、6 级 `100ms` 定时器自动循环（25s 六阶段）与手动停止复位 | [`examples/fountain_control/`](examples/fountain_control/) |

---

## 验证范围声明

- 已在 Windows 11 + `XDPPro 3.8.2` + `TouchWin v2.E.10` 环境下完成全套离线编译与真软件验证：`warehouse_management.xdp`、`fountain_control.xdp` 在 `XDPPro.exe` 冷编译与打开零弹窗；`warehouse_management_hmi.txp` / `warehouse_management_hmi_ethernet.txp` 在 `TWinEx.exe` 直接打开进入首画面零弹窗。
- 本项目聚焦离线工程生成、结构化校验与官方编译器检查，实体 PLC 在线下载与现场通讯实测需连接实际硬件设备完成。

## 开源协议

[MIT License](LICENSE)
