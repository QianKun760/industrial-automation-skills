---
name: xinje-plc
description: 分析信捷 XDPPro 工程及配套 TouchWin XJP，制定重构与修改方案，按用户编程约定核对流程和 PLC/HMI 映射，执行离线结构、修改范围及地址重叠检查，并可通过 xinje-xdppro MCP 无头生成、修改与交叉编译 XDP 工程（不提供 PLC 在线下载）。
---

# 信捷 PLC 编程与工程检查

为信捷 PLC／HMI 工程提供分析、编程约定、离线只读核对及无头 MCP 工程构建。现有 Python 脚本负责离线只读分析与范围/逻辑审查；需要无头新建、修改或交叉编译 `.xdp` 工程时，使用已配置的 `xinje-xdppro` MCP 工具。

## 核心约定

- **动作和流程判断写在梯形图，ST 用于数值计算和轴控指令封装。** 新编或重构时，在梯形图中集中生成每个动作的最终命令，便于现场沿按钮、许可、命令和反馈在线排查。
- **注释简短、中文、具体。** 梯形图优先软元件注释，写明传感器、动作或状态；ST 计算段简要说明用途和必要单位。
- **用最直接的实现。** 复用现有寄存器、线圈、轴动作及完成状态。沿用内部接口已经保证的类型和约定，只在外部输入或读写边界做必要校验。异常应明确报告。具体规则见 [用户编程约定](references/user-programming-conventions.md)。
- **按本次范围修改。** 只改任务所需的文件、网络、POU 和语句。普通优化保留原有功能、编号、映射及未要求修改的注释；迁移按本次指定的地址基准。只参考模板结构时，不带入案例机器的变量和工艺。
- **手动点动按轴类型选变量。** 总线用 `StrAxisJOG`，脉冲用 `strJOG`。本次包含触摸屏时，将对应 PLC 地址映射到屏幕控件。
- **自动流程按模块防重复启动。** 模块入口加启动自锁。新编或重编步序时，优先使用数值较小且留有间隔的步号，便于用示波器检查。编写和审查时核对线圈写入顺序与扫描周期，尤其避免用上升沿直接驱动 `OUT` 传递动作请求。

分析程序、编写方案或审查修改时，读取 [用户编程约定](references/user-programming-conventions.md)。本次用户明确要求优先于历史默认偏好；机器专属地址、轴号、参数和暂停例外放在工程资料中，绑定对应文件版本及哈希。

本次涉及 HMI 页面设计、改造或审查时，按 [HMI 与参数](references/user-programming-conventions.md#hmi-与参数) 安排主界面与子页，向用户确认尚未明确的主界面控件。PLC 映射应提供可用的命令和实际状态，便于屏幕分别显示操作请求和运行反馈。

## 识别工程与任务

1. 使用本次指定的已保存文件，记录绝对路径、SHA256、工程内 PLC 型号和版本。不要根据文件名认定型号，也不要自行选取目录中“最新”的备份。区分输入工程、模板和候选修改件。
2. 识别本次是说明／方案、只读检查，还是已授权的修改。仅分析时不改工程；修改时默认保留原件、另存副本，明确涉及的流程、POU、地址与 HMI 页面。
3. 涉及指令、系统寄存器、通信、类型或单位时，按实际型号和版本查 [本机资料索引](references/local-manuals.md)，针对当前问题查阅，不要求每次通读全部手册。必要信息已在工程或本地资料中时先查找；无法确定且会改变动作或映射时再向用户澄清。
4. 当前任务若限定“POU 修改前询问”“先给方案”等，遵守该任务的边界；已明确授权的必要工作继续执行，不重复请求同一项确认。

## 离线检查工具

脚本仅依赖 Python 标准库，本机可用 `py -3`。命令中的 `SKILL` 是本技能目录，其余占位符替换为绝对路径；报告写在工程工作目录，不能覆盖输入文件或已有报告。

**复用原则**：检查 XDP 工程、查梯形图/ST 源码、查双线圈与 SET/RST 冲突、查交叉引用或对比代码差异时，**必须优先直接调用以下现成脚本，不要每次临时重写解包/解析 Python 脚本**；仅当现有脚本确实未覆盖某类专用分析时再补充最小化脚本（若属高频需求，应沉淀进 `xdp_tool.py`）。

```powershell
# 1. 宏观结构、范围与地址检查
py -3 "SKILL/scripts/inspect_project.py" "INPUT" --output "REPORT.json"
py -3 "SKILL/scripts/compare_scope.py" "BEFORE" "AFTER" --output "REPORT.json"
py -3 "SKILL/scripts/check_addresses.py" "INPUT.xdp" --output "REPORT.json"

# 2. 日常程序审查、逻辑冲突检查与源码查询（统一复用工具）
py -3 "SKILL/scripts/xdp_tool.py" check-logic "INPUT.xdp" [--target M100] [--near-rows 5] [--output "REPORT.json"]
py -3 "SKILL/scripts/xdp_tool.py" xref "INPUT.xdp" M100 Y0 bPause
py -3 "SKILL/scripts/xdp_tool.py" dump "INPUT.xdp" [--lad [模块名]] [--st [POU名]] [--group 关键词] [--lines 100:200]
py -3 "SKILL/scripts/xdp_tool.py" search "INPUT.xdp" "关键词或正则"
py -3 "SKILL/scripts/xdp_tool.py" comments "INPUT.xdp" [--filter 关键词]
py -3 "SKILL/scripts/xdp_tool.py" diff-code "BEFORE.xdp" "AFTER.xdp"

# 3. 官方 XDPPro 编译器验证（交付任何新建或修改的 XDP 前必跑）
py -3 "SKILL/scripts/compile_check.py" "OUTPUT.xdp"
```

- **强制编译门禁 (`compile_check.py`)**：调用本机 XDPPro 3.8.1a 官方 `Compile.dll` + `ModelManager` + `InstInfo.data`，按工程内实际 PLC 型号执行 `EditNode`（逐格语法/操作数/软元件范围检查）、`CheckAllRules`（梯形图规则检查）与 `LadToInst`（梯形图转指令表）。**任何 XDP 编写或修改交付前都必须先通过编译验证，严禁交付未编译通过的 XDP**（注：含 IEC 标签/ST POU 的工程仍须在 XDPPro 界面内完成原生完整编译）。

- **结构检查 (`inspect_project.py`)**：读取 XDP 的 XML、PLC 型号／版本、POU、全局变量和类型；读取 XJP 的页面／控件数量及页面内原始地址引用。XJP 原始引用必须结合通信驱动和站号解释。
- **范围对比 (`compare_scope.py`)**：先查看字节变化成员和结构路径，再依据本次要求设置可选 `--policy`。无策略时只报告差异，不自动判为符合授权。
- **地址检查 (`check_addresses.py`)**：核对全局变量显式映射和已保存匿名分配范围。重复映射可能是有意别名，不能自动搬移地址。指令内硬编码地址、HMI 地址解释及编译器重新分配布局仍需单独核对。
- **逻辑冲突与代码查询 (`xdp_tool.py`)**：
  - `check-logic`：一键检查双线圈（多处 `OUT`）、`OUT` 与 `SET/RST/ZRST/ST` 混用、同条件或紧邻行先 `SET` 后 `RST`（及反序）、跨 LAD/ST 同写、只 `SET` 无 `RST`／只 `RST` 无 `SET`、重复定时器/计数器编号、LAD 功能块内部双线圈（含 `ZRST/ZSET` 区间展开与中文软元件注释）。
  - `xref`：按扫描顺序列出指定软元件/变量在全部 LAD 与 ST 中的读写位置。
  - `dump` / `search` / `comments` / `diff-code`：直接查看梯形图网络、ST 源码、全文搜索、注释导出和两版本代码级差异。

运行前按任务阅读 [检查工具说明](references/checks.md)，结合 `limitations`、`unresolved`、退出码及截断状态解释覆盖范围。“未发现重叠”仅指已解析的已保存范围。

## MCP 无头工程读写与编译（`xinje-xdppro`）

在已授权新建或修改 `.xdp` 工程时，可调用 `xinje-xdppro` MCP 工具执行零界面读写与官方编译器校验（`STToC` + `arm-none-eabi-gcc`），并仍严格遵守上文核心编程约定：

- **环境自检与机型归一化**：首次建包或修改前先调用 `xdp_doctor` 确认本机 `XDPPro`、编译器与零界面工作进程正常；涉及新建或型号确认时用 `xdp_list_models` 归一化订货后缀（如 `XDH-60T4-E -> XDH-60T4`）。
- **与只读脚本分工**：源码查看、双线圈/交叉引用排查、改动范围与地址重叠核对仍优先用本技能的 `xdp_tool.py` / `compare_scope.py` / `check_addresses.py`；结构体、全局变量（含 `HD` 保持区）、C/ST POU、多分支梯形图 IL 及注释的无头写入与交叉编译使用 `xdp_*` MCP 工具。
- **C 结构体 16 位字对齐与编码**：XDPPro C 中 `BOOL` 与 `STRING(N)` 均为 1 字节对齐；若结构体成员需被 HMI 直接读写，用 `INT`（2 字节）替代 `BOOL`，`STRING(N)` 选奇数容量（如 `STRING(21)` = 22 字节 = 11 字），确保所有成员落在偶数 16 位字边界。C 代码内需在屏上按 GBK 显示的中文常量优先使用八进制/十六进制 GBK 转义。
- **梯形图定时器与启停**：XD/XDH `TMR` 为三操作数（`TMR T0 K50 K100`，`xdp_write_ladder_il` 会自动将 2 操作数写法补全为 `K100`）；启停优先采用上升沿脉冲（`LDP`/`ORP`），避免停止后因上位机置位残留而误重启。
- **双门禁验证**：通过 MCP 新建或改写 `.xdp` 后，必须调用 `xdp_compile_project` 确认 `ok: true`、`pouResults[*].compileSuccess: true`、`ladderCheck: "OK"`，并配合 `compare_scope.py` 与 `xdp_tool.py check-logic` 复核改动范围和逻辑冲突。
- **HMI 工具边界**：本机常用 **TouchWin Pro（`.xjp`，TS 系列）**；`xinje-touchwin` MCP 仅适用于经典版 **TouchWin v2.E.10（`.txp`，TD/TG/TM/TH 系列）**，不要对 `.xjp` 工程调用 `tw_*` 工具。

## 修改与验证

用户授权修改时，本技能的脚本可检查前后差异，但不证明所用改写方法可靠。XDP 梯形图存在多份表示，XJP 包含关联资源；不能只改一处文本便认定完整。

动手前明确修改范围、影响动作的假设和可验证的完成条件。关键条件有歧义时，先用现有工程和资料核实，必要时向用户确认。完成后按约定条件逐项验证，并比较保存前后的实际改动范围。

POU 或结构体声明变化会影响实例占用、数组步长和 HMI 地址。即使起始地址或保存范围未变，也要检查声明依赖，并用原生分配结果复核；脚本不推算私有编译器的对齐规则。相关细节见 [格式与验证边界](references/formats-and-validation.md)。

按任务需要执行并分别报告静态检查、官方语法检查、原生转换／完整编译、保存后重开、实际硬件联调；某一项通过不能替代其余项。原生保存可能重写无关配置，保存后再次比较范围。未完成的验证明确标为未验证，不把源码生成或 ZIP／XML 合法性写成“工程已可运行”。

操作 XDPPro／TouchWin 界面时使用环境提供的 computer-use 技能；本技能不包含界面控制实现。本地文件修改或检查不构成 PLC 下载、在线写值或设备运动授权。

## 交付

先说明结果，提供文件绝对路径；修改任务用简明对照表说明位置、原行为、新行为、原因及地址／HMI 影响。先用现场动作和中文注释讲清运行关系，线圈号按 [沟通与交付](references/user-programming-conventions.md#沟通与交付) 补充。给出实际完成的验证及材料限制。
