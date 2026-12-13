---
name: xinje-automation
description: Headless workflow for building and verifying Xinje XDPPro PLC (.xdp: Ladder/C/ST/RETAIN) and TouchWin HMI (.txp: TD/TG/TM multi-screen projects) using xinje-xdppro and xinje-touchwin MCP tools.
---

# Xinje PLC + HMI Headless Engineering Workflow

Use this skill whenever generating, editing, compiling, or auditing Xinje XD/XL/XG/XDH PLC programs (`.xdp`) and TouchWin TD/TG/TM/TH HMI projects (`.txp`).

## 1. Environment Check First

Before generating any project:
1. Call `xdp_doctor` (PLC) and `tw_doctor` (HMI) to confirm local `XDPPro` and `TouchWin` installations, ARM GCC compiler, and panel template paths.
2. Call `xdp_list_models` / `tw_list_panels` to normalize customer ordering suffixes (e.g. `XDH-60T4-E` -> `XDH-60T4`; `TD765` / `TD` -> `TG60\TG765` `800x480`).

## 2. Xinje PLC Best Practices (`xinje-xdppro`)

- **Fixed Modbus & HMI Addressing**: Map HMI-facing variables to low fixed `D` / `HD` addresses (`D80+`, `D100+`, `D200+`) or retentive `HD` tables (`HD100+`, `HD200+`) via `mapAddress`. Preserve PLC factory network (`IsAuto`) and serial settings unless explicitly requested.
- **16-Bit Word Alignment for C Structs Shared with HMI**:
  - In XDPPro C (`arm-none-eabi-gcc`), `BOOL` is `1` byte (`alignof = 1`) and `STRING(N)` is `struct { char STR[N+1]; }` (`alignof = 1`).
  - Whenever a struct field will be read/written directly by HMI (`DisAscEx`, `ChineseInputEx`, `DisPLCEx`), use `INT` (`2` bytes) instead of `BOOL` and ODD `STRING(N)` capacities (e.g. `STRING(21)` = `22` bytes = `11` words, `STRING(25)` = `26` bytes = `13` words) so **every member starts on an even 16-bit word offset (`D[k]` / `HD[k]`)**.
- **Explicit GBK Byte Literals in C Code**:
  - If writing Chinese literals inside C POUs that will be displayed on TouchWin (`CP936`/`GBK`), prefer octal/hex GBK escapes (`"\300\356..."`) so C string memory is 100% independent of the host OS UTF-8/ANSI compiler codepage.
- **Ladder Timer (`TMR`) Syntax**:
  - Xinje XD/XDH `TMR` takes 3 operands (`TMR T0 K50 K100`, where `K100` = 100ms timebase). `xdp_write_ladder_il` automatically normalizes 2-operand `TMR T0 K50` to `TMR T0 K50 K100`.
  - Prefer rising-edge start pulses (`LDP X0` / `ORP M0`) so manual stop (`ANI X1` / `ANI M1`) never immediately restarts if a software monitor bit stays `1`.
- **Mandatory Verification**: Always confirm `xdp_compile_project` reports `ok: true`, `pouResults[*].compileSuccess: true`, and `ladderCheck: "OK"`.

## 3. Xinje TouchWin HMI Best Practices (`xinje-touchwin`)

- **Driver Selection**: Never leave the default `x_net` driver in blank templates when targeting Modbus RTU/TCP. `tw_create_project` and `tw_build_project` configure `xinje_xd` on `COM1 PLC口` (`19200, 8, Even, 1, station=1`) and/or `xinje_xd_modbustcp` on Ethernet (`192.168.6.6:502, station=1`).
- **Dual-Port Consistency**: Match `defaultPort` (`"serial"` vs `"ethernet"`) to the field wiring, or generate separate Serial and Ethernet `.txp` deliverables from the same screen layout JSON.
- **Chinese PinYin & Permission Gating**:
  - Use `"type": "string_input"` with `"allowChinese": true` and word-aligned `wordLength` for GBK operator names/remarks (automatically binds `SysWindow 60007 + 60008`).
  - Combine TouchWin native `"passwordLevel": 1..9` (`adminPassword` -> `PSB60` / `SysScreen 60001`) with PLC-side role state (`D104 = 0/1`) for strict Visitor vs Admin isolation.
- **Mandatory Verification**: Always run `tw_verify_project` (embedded automatically in `tw_build_project`) to confirm `checksumsValid: true`, `roundTripMismatches: 0`, and `errors: []`.
