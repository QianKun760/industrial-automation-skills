"""Reusable read-only query, inspection, and logic-audit tool for Xinje XDP projects (stdlib only).

Subcommands:
  check-logic  Audit double coils, OUT+SET/RST mixing, SET/RST conflicts/order,
               unmatched SET/RST, duplicate timers/counters, and cross-LAD/ST writes.
  xref         Show all reads/writes of one or more coils/registers/variables in scan order.
  dump         Print readable LAD rungs (with group/line/comments) or ST POU source code.
  search       Search text/regex across LAD instructions, LAD comments, ST code, globals, reg comments.
  comments     Export register comments and/or global variables (with optional filter).
  diff-code    Show readable unified diff of LAD rungs and ST POUs between two XDP files.
"""
import argparse
import collections
import difflib
import json
from pathlib import Path
import re
import sys

from project_common import Project, Unsupported, emit, run_cli


# Right-half continuation node types for 2-column comparison contacts in CompressLadNodes.
DOUBLE_WIDTH_RIGHT_TYPES = {'5', '7', '9', '11', '27', '29'}

# Bit-register prefixes that support ZRST / ZSET range expansion.
BIT_RANGE_RE = re.compile(r'^(M|HM|SM|S|HS|Y|T|C)(\d+)$', re.I)

# ST assignment pattern: lhs := rhs;  (excludes <=, >=, <>, ==)
ST_ASSIGN_RE = re.compile(
    r'(?<![:<>=!])([A-Za-z_][A-Za-z0-9_.\[\]]*)\s*:=\s*([^;]+);'
)

# Output/write instructions in LAD (op -> target arg index or special handler)
LAD_BIT_COIL_OPS = {'OUT', 'SET', 'RST', 'PLS', 'PLF', 'ALT', 'ALTP'}
LAD_RANGE_BIT_OPS = {'ZRST', 'ZSET'}
LAD_TIMER_OPS = {'TMR', 'OUT_T', 'TMRH', 'TMRL'}
LAD_COUNTER_OPS = {'CNT', 'DCNT', 'OUT_C'}


def parse_reg_comments(project, plc):
    """Return {reg_name: comment} from plc/regcomment.xmd if present."""
    member = f'{plc}/regcomment.xmd'
    if member not in project.members or not project.members[member].strip():
        return {}
    root = project.root(member)
    comments = {}
    compressed = root.findtext('CompressRegComments') or ''
    for line in compressed.splitlines():
        line = line.strip()
        if not line or ':' not in line:
            continue
        reg, text = line.split(':', 1)
        reg = reg.strip()
        if reg:
            comments[reg] = text.strip()
    # Fallback for uncompressed RegComments if any
    for item in root.findall('.//RegComments/*'):
        reg = (item.findtext('RegName') or item.findtext('Name') or '').strip()
        text = (item.findtext('Comment') or item.findtext('Text') or '').strip()
        if reg and text and reg not in comments:
            comments[reg] = text
    return comments


def parse_lad_line_nodes(rest):
    """Parse one row of CompressLadNodes into a list of (col, flag, ntype, text)."""
    rest = rest.rstrip('\r\n')
    if not rest:
        return []
    # Comment rows have the form: 0,0,25,;comment text, (comment text itself may contain commas)
    m = re.match(r'^(\d+),(\d+),25,(;.*),$', rest)
    if m:
        return [(int(m.group(1)), int(m.group(2)), '25', m.group(3))]
    # General parsing: split on commas, each node is 4 fields (col, flag, ntype, text)
    # Note: FB call text may contain commas only rarely; handle cleanly via regex first.
    parts = rest.split(',')
    if parts and parts[-1] == '':
        parts = parts[:-1]
    nodes = []
    if len(parts) % 4 == 0:
        for i in range(0, len(parts), 4):
            col_s, flag_s, ntype, text = parts[i], parts[i + 1], parts[i + 2], parts[i + 3]
            if ntype in DOUBLE_WIDTH_RIGHT_TYPES:
                continue
            try:
                nodes.append((int(col_s), int(flag_s), ntype, text))
            except ValueError:
                nodes.append((0, 0, ntype, text))
    else:
        # Fallback regex when text contains commas
        for m in re.finditer(r'(\d+),(\d+),(\d+),([^,]*)(?:,|$)', rest):
            col_s, flag_s, ntype, text = m.groups()
            if ntype in DOUBLE_WIDTH_RIGHT_TYPES:
                continue
            nodes.append((int(col_s), int(flag_s), ntype, text))
    return nodes


def parse_lad_modules(project, plc):
    """Parse all LAD modules from plc/ladmodules.xmd (fallback: ladnodes_instlist.xmd)."""
    modules = []
    lad_member = f'{plc}/ladmodules.xmd'
    if lad_member in project.members and project.members[lad_member].strip():
        root = project.root(lad_member)
        for mod in root.findall('.//LadModuleInfo'):
            mod_id = mod.findtext('ID', '')
            caption = mod.findtext('Caption', '') or f'Module_{mod_id}'
            cn = mod.findtext('./LadNodes/CompressLadNodes') or ''
            rows = _parse_compress_lad_nodes(cn)
            modules.append(dict(id=mod_id, caption=caption, rows=rows))
    elif f'{plc}/ladnodes_instlist.xmd' in project.members:
        root = project.root(f'{plc}/ladnodes_instlist.xmd')
        cn = root.findtext('./LadNodes/CompressLadNodes') or ''
        rows = _parse_compress_lad_nodes(cn)
        modules.append(dict(id='1', caption='梯形图', rows=rows))
    return modules


def _parse_compress_lad_nodes(cn):
    rows = []
    current_group = ''
    pending_comment = ''
    for raw_line in cn.splitlines():
        raw_line = raw_line.strip()
        if not raw_line or ':' not in raw_line:
            continue
        row_s, rest = raw_line.split(':', 1)
        try:
            row_num = int(row_s)
        except ValueError:
            continue
        nodes = parse_lad_line_nodes(rest)
        if not nodes:
            continue
        # Track GROUP/GROUPE comments for readable context
        if len(nodes) == 1 and nodes[0][2] == '25':
            pending_comment = nodes[0][3].lstrip(';').strip()
            rows.append(dict(row=row_num, group=current_group, comment=pending_comment, nodes=nodes))
            continue
        if len(nodes) == 1 and nodes[0][2] == '14':
            op = nodes[0][3].strip()
            if op == 'GROUP':
                current_group = pending_comment or f'GROUP@{row_num}'
            elif op == 'GROUPE':
                current_group = ''
            pending_comment = ''
            rows.append(dict(row=row_num, group=current_group, comment='', nodes=nodes))
            continue
        rows.append(dict(row=row_num, group=current_group, comment=pending_comment, nodes=nodes))
        pending_comment = ''
    return rows


def parse_st_pous(project, plc):
    """Return list of ST POUs with source code lines."""
    pous = []
    member = f'{plc}/poulist.xmd'
    if member not in project.members:
        return pous
    root = project.root(member)
    for group in ['STPOUList', 'POUList']:
        for p in root.findall(f'./{group}/*'):
            lang = p.findtext('Language', '')
            code = p.findtext('SourceCode', '') or ''
            if lang == 'ST' or code.strip():
                pous.append(dict(
                    name=p.findtext('Name', ''),
                    language=lang or 'ST',
                    code=code,
                ))
    return pous


def strip_st_comments(code):
    """Replace // and (* ... *) comments with spaces while keeping line numbers intact."""
    def _blank(m):
        return '\n' * m.group(0).count('\n')
    code = re.sub(r'\(\*.*?\*\)', _blank, code, flags=re.S)
    code = re.sub(r'/\*.*?\*/', _blank, code, flags=re.S)
    code = re.sub(r'//[^\n]*', '', code)
    return code


def expand_bit_range(start_addr, end_addr, max_span=512):
    """Expand ZRST/ZSET bit range like (M2030, M2032) -> ['M2030', 'M2031', 'M2032']."""
    m1 = BIT_RANGE_RE.match(start_addr.strip())
    m2 = BIT_RANGE_RE.match(end_addr.strip())
    if not m1 or not m2:
        return [start_addr.strip()] if start_addr.strip() else []
    p1, n1 = m1.group(1).upper(), int(m1.group(2))
    p2, n2 = m2.group(1).upper(), int(m2.group(2))
    if p1 != p2 or n2 < n1 or (n2 - n1) > max_span:
        return [f'{start_addr}..{end_addr}']
    return [f'{p1}{i}' for i in range(n1, n2 + 1)]


def format_lad_row(row_obj):
    """Format a parsed LAD row into a compact human-readable string."""
    parts = []
    for col, flag, ntype, text in row_obj['nodes']:
        parts.append(text.replace('\t', ' '))
    return ' | '.join(parts)


def extract_row_condition(row_obj):
    """Return a normalized condition signature (left-side contacts) for a LAD row."""
    conds = []
    for col, flag, ntype, text in row_obj['nodes']:
        if ntype in {'2', '3', '4', '6', '8', '10', '26', '28', '30', '31', '83'}:
            conds.append(text.replace('\t', ' ').strip())
    return ' & '.join(conds)


def extract_lad_writes(mod):
    """Extract all coil/bit/timer/counter write operations from one LAD module."""
    writes = []
    timers = []
    counters = []
    for r in mod['rows']:
        cond = extract_row_condition(r)
        row_text = format_lad_row(r)
        for col, flag, ntype, text in r['nodes']:
            if ntype in {'25', '14'}:
                continue
            tokens = [t.strip() for t in text.split('\t') if t.strip()]
            if not tokens:
                continue
            op = tokens[0].upper()
            if op in LAD_BIT_COIL_OPS and len(tokens) >= 2:
                target = tokens[1]
                writes.append(dict(
                    target=target,
                    op=op,
                    source='LAD',
                    module=mod['caption'],
                    group=r['group'],
                    row=r['row'],
                    condition=cond,
                    summary=row_text,
                ))
            elif op in LAD_RANGE_BIT_OPS and len(tokens) >= 3:
                expanded = expand_bit_range(tokens[1], tokens[2])
                for t in expanded:
                    writes.append(dict(
                        target=t,
                        op=op,
                        source='LAD',
                        module=mod['caption'],
                        group=r['group'],
                        row=r['row'],
                        condition=cond,
                        summary=row_text,
                        range_expr=f'{op} {tokens[1]} {tokens[2]}',
                    ))
            elif op in LAD_TIMER_OPS and len(tokens) >= 2:
                timers.append(dict(
                    target=tokens[1],
                    op=op,
                    module=mod['caption'],
                    group=r['group'],
                    row=r['row'],
                    summary=row_text,
                ))
            elif op in LAD_COUNTER_OPS and len(tokens) >= 2:
                counters.append(dict(
                    target=tokens[1],
                    op=op,
                    module=mod['caption'],
                    group=r['group'],
                    row=r['row'],
                    summary=row_text,
                ))
    return writes, timers, counters


def extract_st_writes(st_pous):
    """Extract assignments from ST POUs."""
    writes = []
    for pou in st_pous:
        clean = strip_st_comments(pou['code'])
        lines = clean.splitlines()
        for idx, line in enumerate(lines, start=1):
            for m in ST_ASSIGN_RE.finditer(line):
                lhs = m.group(1).strip()
                rhs = m.group(2).strip()
                # Classify boolean-like literal writes for clearer SET/RST comparison
                rhs_u = rhs.upper()
                if rhs_u in {'TRUE', '1'}:
                    op = 'ST_SET'
                elif rhs_u in {'FALSE', '0'}:
                    op = 'ST_RST'
                else:
                    op = 'ST_ASSIGN'
                writes.append(dict(
                    target=lhs,
                    op=op,
                    source='ST',
                    module=pou['name'],
                    group=pou['name'],
                    row=idx,
                    condition='',
                    summary=line.strip(),
                ))
    return writes


def cmd_check_logic(args):
    p = Project(args.input)
    if p.kind != 'xdp':
        raise Unsupported('check-logic only supports XDP projects')

    report = dict(project=p.identity(), plcs=[])
    any_high_issue = False

    for plc in p.plcs:
        comments = parse_reg_comments(p, plc)
        lad_mods = parse_lad_modules(p, plc)
        st_pous = parse_st_pous(p, plc)

        # Separate main LAD vs LAD FBs so local FB variables (like bErr) aren't conflated with main LAD
        all_main_writes = []
        fb_writes_by_mod = {}
        all_timers = []
        all_counters = []

        for idx, mod in enumerate(lad_mods):
            w, tm, ct = extract_lad_writes(mod)
            if idx == 0 or mod['id'] == '1':
                all_main_writes.extend(w)
                all_timers.extend(tm)
                all_counters.extend(ct)
            else:
                fb_writes_by_mod[mod['caption']] = w

        st_writes = extract_st_writes(st_pous)

        # Group writes by target for main LAD + ST (global scope)
        # Note: ST local variables might share a name only rarely; check global var list + reg pattern
        global_names = {v['name'] for v in p.variables(plc)}
        reg_re = re.compile(r'^(X|Y|M|HM|SM|S|HS|D|HD|SD|T|C)\d+(\.\d+)?$', re.I)

        by_target = collections.defaultdict(list)
        for w in all_main_writes:
            by_target[w['target']].append(w)
        for w in st_writes:
            base_var = re.split(r'[.\[]', w['target'])[0]
            if w['target'] in by_target or base_var in global_names or reg_re.match(w['target']):
                by_target[w['target']].append(w)

        double_out = []
        out_mixed_with_set_rst = []
        cross_lad_st_writes = []
        same_or_adjacent_set_rst = []
        same_condition_set_rst = []
        set_only = []
        rst_only = []

        for target, events in sorted(by_target.items()):
            # Filter if user asked for specific target
            if args.target and target.lower() != args.target.lower():
                continue

            ops = [e['op'] for e in events]
            out_events = [e for e in events if e['op'] == 'OUT']
            set_events = [e for e in events if e['op'] in {'SET', 'ZSET', 'ST_SET'}]
            rst_events = [e for e in events if e['op'] in {'RST', 'ZRST', 'ST_RST'}]
            lad_events = [e for e in events if e['source'] == 'LAD']
            st_events = [e for e in events if e['source'] == 'ST']
            comment = comments.get(target, '')

            # 1. Classic double OUT coil
            if len(out_events) > 1:
                any_high_issue = True
                double_out.append(dict(
                    target=target,
                    comment=comment,
                    count=len(out_events),
                    locations=[_loc(e) for e in out_events],
                ))

            # 2. OUT mixed with SET/RST/ZRST/PLS/PLF/ALT/ST write
            other_than_out = [e for e in events if e['op'] != 'OUT']
            if out_events and other_than_out:
                any_high_issue = True
                out_mixed_with_set_rst.append(dict(
                    target=target,
                    comment=comment,
                    timeline=[_loc(e) for e in events],
                ))

            # 3. Cross LAD and ST writes on same coil/variable
            if lad_events and st_events:
                cross_lad_st_writes.append(dict(
                    target=target,
                    comment=comment,
                    timeline=[_loc(e) for e in events],
                ))

            # 4. In LAD: SET followed by RST (or vice versa) on same row, adjacent rows, or identical condition
            lad_sr = [e for e in lad_events if e['op'] in {'SET', 'RST', 'ZSET', 'ZRST'}]
            for i in range(len(lad_sr) - 1):
                a, b = lad_sr[i], lad_sr[i + 1]
                a_is_set = a['op'] in {'SET', 'ZSET'}
                b_is_set = b['op'] in {'SET', 'ZSET'}
                if a_is_set != b_is_set:
                    row_gap = abs(b['row'] - a['row'])
                    if row_gap <= args.near_rows:
                        same_or_adjacent_set_rst.append(dict(
                            target=target,
                            comment=comment,
                            row_gap=row_gap,
                            first=_loc(a),
                            second=_loc(b),
                        ))
            # Check identical non-empty condition driving both SET and RST
            if set_events and rst_events:
                set_conds = {e['condition']: e for e in lad_sr if e['op'] in {'SET', 'ZSET'} and e['condition']}
                for e in lad_sr:
                    if e['op'] in {'RST', 'ZRST'} and e['condition'] in set_conds:
                        any_high_issue = True
                        same_condition_set_rst.append(dict(
                            target=target,
                            comment=comment,
                            condition=e['condition'],
                            set_loc=_loc(set_conds[e['condition']]),
                            rst_loc=_loc(e),
                        ))

            # 5. Unmatched SET-only or RST-only (no OUT)
            if not out_events:
                if set_events and not rst_events and not any(e['op'] == 'ST_ASSIGN' for e in events):
                    set_only.append(dict(
                        target=target,
                        comment=comment,
                        locations=[_loc(e) for e in set_events],
                    ))
                elif rst_events and not set_events and not any(e['op'] == 'ST_ASSIGN' for e in events):
                    rst_only.append(dict(
                        target=target,
                        comment=comment,
                        locations=[_loc(e) for e in rst_events],
                    ))

        # 6. Duplicate timers / counters
        dup_timers = _find_duplicates(all_timers, comments)
        dup_counters = _find_duplicates(all_counters, comments)
        if dup_timers or dup_counters:
            any_high_issue = True

        # 7. Per-LAD-FB internal double coil check
        fb_issues = []
        for fb_name, wlist in fb_writes_by_mod.items():
            fb_by_t = collections.defaultdict(list)
            for w in wlist:
                fb_by_t[w['target']].append(w)
            for target, events in fb_by_t.items():
                outs = [e for e in events if e['op'] == 'OUT']
                if len(outs) > 1 or (outs and len(events) > len(outs)):
                    any_high_issue = True
                    fb_issues.append(dict(
                        fb=fb_name,
                        target=target,
                        timeline=[_loc(e) for e in events],
                    ))

        plc_report = dict(
            plc=plc,
            summary=dict(
                double_out_count=len(double_out),
                out_mixed_count=len(out_mixed_with_set_rst),
                same_condition_set_rst_count=len(same_condition_set_rst),
                near_set_rst_count=len(same_or_adjacent_set_rst),
                cross_lad_st_write_count=len(cross_lad_st_writes),
                set_only_count=len(set_only),
                rst_only_count=len(rst_only),
                duplicate_timer_count=len(dup_timers),
                duplicate_counter_count=len(dup_counters),
                fb_double_coil_count=len(fb_issues),
            ),
            double_out=double_out,
            out_mixed_with_set_rst=out_mixed_with_set_rst,
            same_condition_set_rst=same_condition_set_rst,
            near_set_rst=same_or_adjacent_set_rst,
            cross_lad_st_writes=cross_lad_st_writes,
            duplicate_timers=dup_timers,
            duplicate_counters=dup_counters,
            fb_double_coils=fb_issues,
            set_only=set_only if args.include_unmatched else set_only[:30],
            rst_only=rst_only if args.include_unmatched else rst_only[:30],
        )
        if not args.include_unmatched:
            if len(set_only) > 30:
                plc_report['set_only_truncated'] = True
            if len(rst_only) > 30:
                plc_report['rst_only_truncated'] = True
        report['plcs'].append(plc_report)

    report['status'] = 'issues_found' if any_high_issue else 'completed'
    report['limitations'] = [
        'Static scan-order audit only; does not prove runtime mutual exclusion of different step conditions.',
        'Indirect addressing (e.g., pointer/array index) and HMI direct writes are not statically resolved.',
        'SET-only / RST-only items may be intentionally paired with HMI buttons or power-up/reset routines.',
    ]
    emit(report, args.output)
    return 1 if any_high_issue else 0


def _loc(e):
    d = dict(
        source=e['source'],
        module=e['module'],
        group=e['group'],
        row=e['row'],
        op=e['op'],
        summary=e['summary'],
    )
    if e.get('range_expr'):
        d['range_expr'] = e['range_expr']
    return d


def _find_duplicates(items, comments):
    by_t = collections.defaultdict(list)
    for item in items:
        by_t[item['target']].append(item)
    dups = []
    for target, locs in sorted(by_t.items()):
        if len(locs) > 1:
            dups.append(dict(
                target=target,
                comment=comments.get(target, ''),
                count=len(locs),
                locations=[dict(module=l['module'], group=l['group'], row=l['row'],
                                op=l['op'], summary=l['summary']) for l in locs],
            ))
    return dups


def cmd_xref(args):
    p = Project(args.input)
    if p.kind != 'xdp':
        raise Unsupported('xref only supports XDP projects')

    targets = args.targets
    target_res = {t: re.compile(r'(?<![A-Za-z0-9_])' + re.escape(t) + r'(?![A-Za-z0-9_])', re.I) for t in targets}
    report = dict(project=p.identity(), targets=targets, plcs=[])

    for plc in p.plcs:
        comments = parse_reg_comments(p, plc)
        lad_mods = parse_lad_modules(p, plc)
        st_pous = parse_st_pous(p, plc)
        gvars = {v['name'].lower(): v for v in p.variables(plc)}

        results = {}
        for t in targets:
            t_re = target_res[t]
            hits = []
            # Scan LAD
            for mod in lad_mods:
                for r in mod['rows']:
                    row_text = format_lad_row(r)
                    matched_ops = []
                    for col, flag, ntype, text in r['nodes']:
                        if ntype in {'25', '14'}:
                            continue
                        tokens = [tok.strip() for tok in text.split('\t') if tok.strip()]
                        if not tokens:
                            continue
                        op = tokens[0].upper()
                        # Direct token match or ZRST/ZSET range match
                        if op in LAD_RANGE_BIT_OPS and len(tokens) >= 3:
                            expanded = [x.lower() for x in expand_bit_range(tokens[1], tokens[2])]
                            if t.lower() in expanded:
                                matched_ops.append(('WRITE', op))
                                continue
                        if any(t_re.search(tok) for tok in tokens[1:]):
                            if op in LAD_BIT_COIL_OPS and len(tokens) >= 2 and t_re.fullmatch(tokens[1]):
                                matched_ops.append(('WRITE', op))
                            elif op in {'MOV', 'DMOV', 'EDMOV', 'FMOV', 'BMOV'} and len(tokens) >= 3 and t_re.fullmatch(tokens[-1]):
                                matched_ops.append(('WRITE', op))
                            else:
                                matched_ops.append(('READ', op))
                    if matched_ops:
                        hits.append(dict(
                            source='LAD',
                            module=mod['caption'],
                            group=r['group'],
                            row=r['row'],
                            access=matched_ops,
                            summary=row_text,
                        ))
            # Scan ST
            for pou in st_pous:
                clean = strip_st_comments(pou['code'])
                for idx, line in enumerate(clean.splitlines(), start=1):
                    if t_re.search(line):
                        is_write = any(t_re.search(m.group(1)) for m in ST_ASSIGN_RE.finditer(line))
                        hits.append(dict(
                            source='ST',
                            module=pou['name'],
                            group=pou['name'],
                            row=idx,
                            access=[('WRITE' if is_write else 'READ', 'ST')],
                            summary=line.strip(),
                        ))

            results[t] = dict(
                comment=comments.get(t, ''),
                global_var=gvars.get(t.lower()),
                hit_count=len(hits),
                hits=hits,
            )
        report['plcs'].append(dict(plc=plc, results=results))

    emit(report, args.output)
    return 0


def cmd_dump(args):
    p = Project(args.input)
    if p.kind != 'xdp':
        raise Unsupported('dump only supports XDP projects')

    line_start, line_end = None, None
    if args.lines:
        m = re.match(r'^(\d+):(\d+)$', args.lines)
        if not m:
            raise ValueError('--lines must be START:END, e.g. 100:200')
        line_start, line_end = int(m.group(1)), int(m.group(2))

    out_lines = []
    for plc in p.plcs:
        out_lines.append(f'=== PLC: {plc} ===')
        if args.lad is not None:
            for mod in parse_lad_modules(p, plc):
                if args.lad and args.lad.lower() not in mod['caption'].lower():
                    continue
                out_lines.append(f'--- LAD Module: {mod["caption"]} ---')
                for r in mod['rows']:
                    if line_start is not None and not (line_start <= r['row'] <= line_end):
                        continue
                    if args.group and args.group.lower() not in (r['group'] or '').lower():
                        continue
                    grp = f'[{r["group"]}] ' if r['group'] else ''
                    out_lines.append(f'{r["row"]:4d}: {grp}{format_lad_row(r)}')
        if args.st is not None:
            for pou in parse_st_pous(p, plc):
                if args.st and args.st.lower() not in pou['name'].lower():
                    continue
                out_lines.append(f'--- ST POU: {pou["name"]} ---')
                for idx, line in enumerate(pou['code'].splitlines(), start=1):
                    if line_start is not None and not (line_start <= idx <= line_end):
                        continue
                    out_lines.append(f'{idx:4d}: {line}')

    text = '\n'.join(out_lines) + '\n'
    if args.output:
        with args.output.open('x', encoding='utf-8') as f:
            f.write(text)
    else:
        sys.stdout.write(text)
    return 0


def cmd_search(args):
    p = Project(args.input)
    if p.kind != 'xdp':
        raise Unsupported('search only supports XDP projects')
    pat = re.compile(args.pattern, re.I if not args.case_sensitive else 0)
    report = dict(project=p.identity(), pattern=args.pattern, plcs=[])

    for plc in p.plcs:
        hits = dict(lad=[], st=[], globals=[], comments=[])
        for mod in parse_lad_modules(p, plc):
            for r in mod['rows']:
                txt = format_lad_row(r)
                if pat.search(txt) or (r['group'] and pat.search(r['group'])):
                    hits['lad'].append(dict(module=mod['caption'], group=r['group'], row=r['row'], text=txt))
        for pou in parse_st_pous(p, plc):
            for idx, line in enumerate(pou['code'].splitlines(), start=1):
                if pat.search(line):
                    hits['st'].append(dict(pou=pou['name'], line=idx, text=line.strip()))
        for v in p.variables(plc):
            if pat.search(v['name']) or pat.search(v['mapping']) or pat.search(v['type']):
                hits['globals'].append(v)
        for reg, cmt in parse_reg_comments(p, plc).items():
            if pat.search(reg) or pat.search(cmt):
                hits['comments'].append(dict(reg=reg, comment=cmt))
        report['plcs'].append(dict(plc=plc, hits=hits))

    emit(report, args.output)
    return 0


def cmd_comments(args):
    p = Project(args.input)
    if p.kind != 'xdp':
        raise Unsupported('comments only supports XDP projects')
    pat = re.compile(args.filter, re.I) if args.filter else None
    report = dict(project=p.identity(), plcs=[])
    for plc in p.plcs:
        cmts = parse_reg_comments(p, plc)
        if pat:
            cmts = {k: v for k, v in cmts.items() if pat.search(k) or pat.search(v)}
        gvars = p.variables(plc)
        if pat:
            gvars = [v for v in gvars if pat.search(v['name']) or pat.search(v['mapping'])]
        report['plcs'].append(dict(plc=plc, reg_comments=cmts, global_vars=gvars))
    emit(report, args.output)
    return 0


def cmd_diff_code(args):
    p1 = Project(args.before)
    p2 = Project(args.after)
    if p1.kind != 'xdp' or p2.kind != 'xdp':
        raise Unsupported('diff-code only supports XDP projects')

    out_lines = [f'BEFORE: {p1.path}', f'AFTER:  {p2.path}', '']
    plcs = sorted(set(p1.plcs) | set(p2.plcs))
    has_diff = False

    for plc in plcs:
        m1 = {m['caption']: [f'[{r["group"]}] {format_lad_row(r)}' for r in m['rows']]
              for m in (parse_lad_modules(p1, plc) if plc in p1.plcs else [])}
        m2 = {m['caption']: [f'[{r["group"]}] {format_lad_row(r)}' for r in m['rows']]
              for m in (parse_lad_modules(p2, plc) if plc in p2.plcs else [])}
        for cap in sorted(set(m1) | set(m2)):
            diff = list(difflib.unified_diff(
                m1.get(cap, []), m2.get(cap, []),
                fromfile=f'{plc}/LAD/{cap} (before)', tofile=f'{plc}/LAD/{cap} (after)', lineterm=''
            ))
            if diff:
                has_diff = True
                out_lines.extend(diff)
                out_lines.append('')

        s1 = {u['name']: u['code'].splitlines() for u in (parse_st_pous(p1, plc) if plc in p1.plcs else [])}
        s2 = {u['name']: u['code'].splitlines() for u in (parse_st_pous(p2, plc) if plc in p2.plcs else [])}
        for name in sorted(set(s1) | set(s2)):
            diff = list(difflib.unified_diff(
                s1.get(name, []), s2.get(name, []),
                fromfile=f'{plc}/ST/{name} (before)', tofile=f'{plc}/ST/{name} (after)', lineterm=''
            ))
            if diff:
                has_diff = True
                out_lines.extend(diff)
                out_lines.append('')

    if not has_diff:
        out_lines.append('No LAD/ST code differences found.')
    text = '\n'.join(out_lines) + '\n'
    if args.output:
        with args.output.open('x', encoding='utf-8') as f:
            f.write(text)
    else:
        sys.stdout.write(text)
    return 1 if has_diff else 0


def build_parser():
    parser = argparse.ArgumentParser(description='Reusable read-only XDP logic audit and query CLI')
    sub = parser.add_subparsers(dest='cmd', required=True)

    p_logic = sub.add_parser('check-logic', help='Audit double coils, OUT+SET/RST mix, SET/RST order/conflicts')
    p_logic.add_argument('input', help='Path to .xdp file')
    p_logic.add_argument('--target', help='Only audit a specific coil/variable name')
    p_logic.add_argument('--near-rows', type=int, default=5, help='Max LAD row distance for adjacent SET/RST warning (default: 5)')
    p_logic.add_argument('--include-unmatched', action='store_true', help='Do not truncate set_only/rst_only lists')
    p_logic.add_argument('--output', type=Path, help='Write JSON report to new file')
    p_logic.set_defaults(func=cmd_check_logic)

    p_xref = sub.add_parser('xref', help='Cross-reference reads/writes of coils/registers/variables in scan order')
    p_xref.add_argument('input', help='Path to .xdp file')
    p_xref.add_argument('targets', nargs='+', help='Target names (e.g. M100 Y0 bPause)')
    p_xref.add_argument('--output', type=Path, help='Write JSON report to new file')
    p_xref.set_defaults(func=cmd_xref)

    p_dump = sub.add_parser('dump', help='Dump readable LAD rungs and/or ST POU code')
    p_dump.add_argument('input', help='Path to .xdp file')
    p_dump.add_argument('--lad', nargs='?', const='', default=None, help='Dump LAD (optional module filter)')
    p_dump.add_argument('--st', nargs='?', const='', default=None, help='Dump ST POUs (optional POU name filter)')
    p_dump.add_argument('--group', help='Filter LAD by GROUP name substring')
    p_dump.add_argument('--lines', help='Line/row range START:END')
    p_dump.add_argument('--output', type=Path, help='Write text output to new file')
    p_dump.set_defaults(func=cmd_dump)

    p_search = sub.add_parser('search', help='Search regex/text across LAD, ST, globals, and reg comments')
    p_search.add_argument('input', help='Path to .xdp file')
    p_search.add_argument('pattern', help='Regex or plain text')
    p_search.add_argument('--case-sensitive', action='store_true')
    p_search.add_argument('--output', type=Path, help='Write JSON report to new file')
    p_search.set_defaults(func=cmd_search)

    p_cmt = sub.add_parser('comments', help='Export register comments and global variables')
    p_cmt.add_argument('input', help='Path to .xdp file')
    p_cmt.add_argument('--filter', help='Optional regex filter')
    p_cmt.add_argument('--output', type=Path, help='Write JSON report to new file')
    p_cmt.set_defaults(func=cmd_comments)

    p_diff = sub.add_parser('diff-code', help='Show unified diff of LAD and ST code between two XDP files')
    p_diff.add_argument('before', help='Original .xdp')
    p_diff.add_argument('after', help='Modified .xdp')
    p_diff.add_argument('--output', type=Path, help='Write diff output to new file')
    p_diff.set_defaults(func=cmd_diff_code)

    return parser


def main():
    parser = build_parser()
    args = parser.parse_args()
    if args.cmd == 'dump' and args.lad is None and args.st is None:
        args.lad = ''
        args.st = ''
    return args.func(args)


if __name__ == '__main__':
    sys.exit(run_cli(main))
