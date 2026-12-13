# 检查工具说明

## 运行与结果

脚本只以只读方式打开输入 ZIP，不解包到磁盘、不加载 DLL、不启动软件、不建立设备连接。输出 JSON 默认为标准输出；`--output` 指定的文件使用独占创建，已有报告不会覆盖。Python 3.10+，无第三方依赖。

共同退出码：`0` 表示本工具已覆盖的检查完成且未发现违规，`1` 表示发现错误/范围违规/重叠，`2` 表示不支持、解析失败或覆盖不完整。务必读取 JSON：`0` 不表示工程能运行，也不保证无地址别名。

## inspect_project.py

读取 ZIP 成员、哈希、大小及 CRC；检查重复成员名；识别 XDP 的 `prjinfo.xmd` 和各 PLC 的 `plcinfo.xmd/poulist.xmd/globalvartablelist.xmd/usertypelist.xmd`，或 XJP 的 `ContextGroup/Context` 和 `PageScreens/*`。

XDP：列出 PLC 型号/版本、ST/LAD POU 名称、源码哈希、声明和映射。XJP：解析页面，统计控件并列出页面内非空 `VarInfo` 原始字段。不输出全局上下文内容，避免把密码等无关配置写进报告。空 XML 成员单独记录，不当作可解析的 XML。未知编码不自动替换字符。

这不是编译器，也不做 ST 数组访问的控制流证明；报告的 XML 合法性不保证所有私有结构有效。

## compare_scope.py

列出 ZIP 成员增删、内容变化、容器元数据变化；XML/JSON 的结构差异用路径表示。仅忽略 XML 的空白缩进和 JSON 的对象键顺序；不忽略代码正文、注释、`ResultCode`、系统页或配置。二进制变化用根路径 `/` 表示。文本值仅输出长度和哈希，避免无关信息外泄；具体代码审查仍需按目标路径读取源文件。

XML 子元素使用标签及 `Name`、`BaseInfo/VarName` 等直接标识生成路径；没有唯一标识则使用同标签下标。JSON 数组使用下标，顺序变化会被报告。以首次报告中的路径配置策略，不猜路径。

可选严格策略（成员名、路径均为精确大小写，没有隐式允许项）：

```json
{
  "allow": {
    "plc1/poulist.xmd": [
      "/SerialPOU/STPOUList/POUInfo[Name=Main]/SourceCode",
      "/SerialPOU/STPOUList/POUInfo[Name=Main]/ResultCode"
    ],
    "PageScreens/1": ["/shapes/0/Property/Keys"]
  },
  "allow_added": ["Resource/OriginalFiles/明确的资源名.xof"],
  "allow_removed": []
}
```

允许路径包含该节点本身及其下级；`/` 显式允许整个成员。示例中的页面下标不适用于所有工程。未经策略允许的差异退出 `1`。默认最多保留 1000 条结构差异，超出则 `truncated=true`，退出 `2`；可增加 `--max-diffs` 后重跑。无策略时 `scope_verdict=not_evaluated`。

声明的变更另列 `layout_review`，追踪 POU/结构体对其他 POU、类型、全局实例的依赖。即便变化位于策略范围内，这些实例仍须由原生分配结果复核。相同起始地址和相同旧范围不代表新声明没有重叠。

## check_addresses.py

检查 XDP 中每个 PLC 各自的顶层全局变量，不把结构体子字段再当独立分配对象。支持：

- 字寄存器 D、HD、SD，十进制编号，按字节区间比较；L 是低字节，H 是高字节。同一字的两个 BOOL 字节互不重叠，但 LREAL 会占 8 字节。
- 位寄存器 M、HM、SM，十进制编号，独立位地址空间。这里不推断它们与其他空间的硬件别名。
- 显式闭区间 `[D100,D103]` 使用文件保存的完整范围；`[D100L,D104L]` 包含首尾字节。已知基本类型（BOOL/BIT、BYTE、SINT/USINT、WORD、INT/UINT、DWORD、DINT/UDINT、REAL、LWORD、LINT/ULINT、LREAL）检查最小容量。
- 单起点映射依基本类型宽度和 `TYPE[数量]` 扩展；未知类型只有明确区间才检查其保存范围。不会从私有布局猜测 POU、指针或结构体大小。数组仅支持正整数维度（如 `INT[9]`、`INT[2,3]`），不推断其他语法。

不支持 X/Y 的八进制编号、间接地址、字符串/用户类型的单起点宽度及复杂地址语法；放入 `unresolved` 并退出 `2`，不当成“无冲突”。未映射的变量同样报告。容量不足和重叠退出 `1`，优先于不完整状态；报告仍包含未覆盖项。

重叠报告包含两变量名、映射原文和重叠字节/位。脚本不访问指令里的硬编码地址，不推导 HMI 原始 VarInfo 的驱动映射，不重新编译类型布局；这些是明确的检查边界。显式范围可以是过期缓存：必须结合声明对比和原生布局复核。

## 自检

```powershell
py -3 "SKILL/scripts/test_checks.py"
```

测试在临时目录构造小工程：高低字节、跨字 LREAL、位地址、未知类型、保存的实例重叠、声明变化但范围未更新、范围策略拒绝额外变更等。实际工程回归记录放在工程资料中，不把机器文件复制进个人技能。
