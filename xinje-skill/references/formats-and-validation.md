# 已知格式和验证边界

本机已观察到 XDPPro 3.8.0a 的 XDP 为 ZIP/XML，TouchWin Pro 的 XJP 为 ZIP/JSON/资源。文件扩展名不保证内部格式相同，脚本必须实际识别；遇到加密或不同版本只报告不支持。

XDP：
- `prjinfo.xmd` 是工程信息；`plc*/plcinfo.xmd` 含型号及工程保存版本。版本字段可能不一致，不能把工程字符串当成当前安装版本。
- `poulist.xmd` 中 `POUList/POUInfo`、`STPOUList/POUInfo` 分别包含梯形图和 ST POU（实际子元素名以输入为准）。`ParamVars` 是声明，`SourceCode` 是 ST 正文，`ResultCode` 是派生编译内容。
- `globalvartablelist.xmd` 中 `GVT/GlobalVars/VarDataInfo/BaseInfo` 的 `VarMap` 为显式映射，`VarAnonMapAddr` 为已保存匿名地址；后者可能在声明修改后过期。
- `usertypelist.xmd` 的 `TypeInfo/Members` 是用户结构定义。
- `ladmodules.xmd` 与 `ladnodes_instlist.xmd` 是相关但不同的梯形图表示。不能将一个文件里的文本修改视为已经一致修改了全部表示。
- **已验证的 XD2 / 经典梯形图编译陷阱（交付前必须跑 `compile_check.py`）**：
  1. **常数操作数必须带字母前缀**：信捷经典梯形图中，整数与浮点常数均须以 `K`（或十六进制 `H`）开头，如 `K0.0`、`K1.0`、`K500.0`、`K179.0708`；直接写裸数字 `0.0` / `1.0` 会触发 `LexInstOperandFormatErr`（界面报错“操作数的首字符不是字母”）。
  2. **比较触点 `NodeTypeEnum` 必须按数据类型匹配**：16位 `LD<>` 是 `8/9`，而 32 位浮点比较 `ELD<` 是 `52/53`、`ELD<=` 是 `56/57`（`ND_EW_NGE_Left/Right`、`ND_EW_LE_Left/Right`），混用会被 XDPPro 拆成两个异常指令框。
  3. **按实际机型核对软元件上限与型号 ID**：例如 `XD2-32` 的 `D` 寄存器范围仅 `D0~D7999`、`HD` 为 `HD0~HD999`（沿用 XDH 模板的 `D8002`/`D8006` 会越界报 `UndefinedInst`），且标准 `XD2-32` 的 `plcinfo.xmd` 为 `DeviceType=3, GroupNo=6, SerialNo=8, ModelNo=4, HW=ARM_M3M4`（`SerialNo=27` 为 `XD2(G)`）。
  4. **按实际固件版本选指令（勿用最新固件独有指令）**：`XD2-32` 现场常见 `3.4.7i` 固件不支持 `ELD<=` 等浮点比较触点（XDPPro 报 `3.4.7i PLC版本不支持该指令`），浮点比较须统一使用 XD 全系列无固件限制的 **`ECMP S1 S2 D`**（结果占 `D` 起连续 3 个位：`>`、`=`、`<`）。
  5. **清理模板结构体时须删整张表而非仅删 `<TypeInfo>`**：删除结构体若仅删 `<TypeInfo>` 而残留 `<UserStructTypeInfo />` 空壳，XDPPro 编译会报“名称不允许为空,成员个数不允许为0”并中断头文件生成；同时须清理 `plcdata.xmd` 中已删 POU 的 `EdgeCommandInfo` 和 `SelectUserDataList`（避免覆盖 PLC 串口配置）。

XJP：
- `ContextGroup/Context` 包含工程上下文，可能含无关敏感配置，检查工具不原样输出。
- `PageScreens/*` 包含页面、`shapes`、`Property`。`VarInfo` 包含设备、站号、寄存器类型、起始地址、数据类型和长度。必须结合本工程驱动解释。
- 控件外观、按下/释放动作、实际 PLC 运行反馈是不同概念；修改颜色不代表增加了运行反馈。
- **已验证的 TouchWin Pro 2.4.0.0 画面编辑陷阱（严禁凭猜测写 JSON 字段，动笔前须先核对同版本参考工程真实控件结构）**：
  1. **矩形底色/边框字段与 BGR 颜色编码**：`GRectangleControl` 实际读取 `Fill.UseFillin` / `Fill.BackColor` / `Fill.EndColor` 与 `UseLine` / `Line.Color`（而非 `Fill.Color` 或 `Border`）；且整型颜色值为 **BGR**（`R | (G << 8) | (B << 16)`），误用 RGB 或错写字段名会导致卡片沿用模板原底色、文字对比度失效。
  2. **按钮/指示灯 SVG 资源尺寸必须与控件外框同步**：`PilotLampCommonControl` 修改大小时，除了 `Property.Size` / `Width` / `Height` / `OutRectW` / `OutRectH`，**必须同步修改** `StatusKeys[i].Item.Width`、`StatusKeys[i].Item.Height` 与 `StatusKeys[i].Item.ImageConfig.Size`（颜色改 `ImageConfig.FillLayer.BeginColor`，格式为 `"R, G, B"` 字符串）；仅改外框会导致底图维持原小尺寸、文字溢出按钮。
  3. **数值输入框位数由 `Accuracy` 控制**：`DigitalControl` 不能只改 `FmtStr`，须同步修改 `Accuracy.Act`（整数位）、`Accuracy.Bct`（小数位）、`WarnUpper.Num` / `WarnLower.Num`，并同步 `Key.Item` 尺寸，否则仍按旧位数显示。
  4. **画布坐标原点偏移**：800×480 等页面的 `pageConfig.cfg.CtxLocation` 常为 `300, 300`，控件的 `Position`、`X`/`Y`、`OutRectX`/`OutRectY` 须叠加该原点偏移。
  5. **窗口编号分区与参考工程残留清理**：TouchWin Pro 中 `1~4999` 为基本画面，**`5001~19999` 为用户子画面/弹出窗口**，`20001+`/`25001+` 才是系统小键盘/系统弹窗。基于参考工程改制新屏时，必须同步清理所有无关的 `PageScreens/2..19999`、`ContextGroup/Context` 中的 `PortVarsInfo.WinVarsDic` 过期项，以及 `PagesGroup/Pages` 中 `GlobalWindow` 的旧 `AlarmLogin` / `AdvanceFunctions` 报警弹窗触发器，避免带入原机器的无关参数页和弹窗。
  6. **静态通过不等于画面可用**：`inspect_project.py` 解析无报错仅说明 JSON 和地址引用合法，**必须**在 TouchWin Pro 中打开核对实际渲染（底色、尺寸、对齐、文字是否溢出）。

已证实的失败模式：POU 新增局部变量使实例变大，起始地址保持不变仍可能与相邻实例重叠；详见工程自己的回归记录。脚本不声称能独立重建信捷编译器布局。

原生验证层次：官方 ST 解析器无语法错误，仅证明解析；梯形图转换不等于完整类型/地址验证；完整编译不等于重开稳定；重开稳定不等于硬件动作正确。需要 GUI 时遵守 computer-use 技能，操作前确认目标窗口。

原生保存曾观察到无关梯形图高度、探针类型和元数据被重写，因此保存后也应运行范围比较。遇到打开卡顿先区分当前文件、原文件和无关工程是否都能复现，不凭单个文件差异断定原因。

这些记录支持检查决策，不把过去的一次直接 ZIP/XML/JSON 改写升级成跨版本可靠改写能力。本技能不携带旧的工程构建脚本。
