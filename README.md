# Industrial Automation Skills & MCP

本仓库整理了工业自动化开发相关的 Agent Skill 与 MCP Server，分为三个模块：

## 目录结构

| 目录 | 说明 |
| --- | --- |
| [`xinje-skill/`](./xinje-skill) | **信捷 Skill (`xinje-plc`)**：用于分析信捷 XDPPro 工程与配套 TouchWin XJP/TXP 工程，执行离线结构检查、地址重叠检测、修改范围对比与编译校验。 |
| [`xinje-mcp/`](./xinje-mcp) | **信捷 MCP (`xinje-automation-mcp`)**：包含 `XinjeXdp.McpServer`、`XinjeTouchWin.McpServer` 及 `XinjeXdp.Worker`，支持无头创建/修改/编译信捷 XDP 工程与 TouchWin HMI 工程（BYOI 模式，不包含厂商专有二进制文件）。 |
| [`sw-skill/`](./sw-skill) | **SolidWorks Skill (`solidworks-automation`)**：SolidWorks CAD 自动化技能、脚本、子技能与 MCP Server，覆盖零件、孔槽、装配、工程图、导出与交付复核。 |

## 使用说明

具体安装与配置步骤请参阅各子目录中的 `SKILL.md` 与 `README.md`：

- [信捷 Skill 说明](./xinje-skill/SKILL.md)
- [信捷 MCP 说明](./xinje-mcp/README.md)
- [SolidWorks Skill 说明](./sw-skill/SKILL.md)
