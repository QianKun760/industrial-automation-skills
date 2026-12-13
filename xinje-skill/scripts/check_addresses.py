"""Check saved top-level global allocations; never guess private compiler layout."""
import collections
import re
import sys
from project_common import Project, Unsupported, arg_parser, emit, run_cli


WIDTHS = {'BOOL': 1, 'BIT': 1, 'BYTE': 1, 'SINT': 1, 'USINT': 1,
          'WORD': 2, 'INT': 2, 'UINT': 2, 'DWORD': 4, 'DINT': 4, 'UDINT': 4,
          'REAL': 4, 'LWORD': 8, 'LINT': 8, 'ULINT': 8, 'LREAL': 8}
WORDS = {'D', 'HD', 'SD'}
BITS = {'M', 'HM', 'SM'}


def type_size(type_name):
    m = re.fullmatch(r'([A-Za-z_]\w*)(?:\[([1-9]\d*(?:\s*,\s*[1-9]\d*)*)\])?', type_name.strip())
    if not m:
        return None, None
    base, dims = m.groups()
    count = 1
    for dim in (dims.split(',') if dims else []):
        count *= int(dim)
    return (WIDTHS[base.upper()] * count if base.upper() in WIDTHS else None), base.upper()


def endpoint(text):
    m = re.fullmatch(r'(HD|SD|HM|SM|D|M)(\d+)([LH]?)', text.strip().upper())
    if not m:
        raise Unsupported('Unsupported address')
    space, number, part = m.groups()
    n = int(number)
    if space in BITS:
        if part:
            raise Unsupported('Byte suffix on bit address')
        return space, n, 1
    return space, n * 2 + (part == 'H'), 1 if part else 2


def allocation(mapping, type_name):
    mapping = mapping.strip()
    width, base = type_size(type_name)
    bounds = re.fullmatch(r'\[\s*([^,]+)\s*,\s*([^,]+)\s*\]', mapping)
    if bounds:
        space, start, _ = endpoint(bounds[1])
        endspace, endstart, lastwidth = endpoint(bounds[2])
        if space != endspace or endstart < start:
            raise Unsupported('Incompatible or reversed range')
        end = endstart + lastwidth  # exclusive
    else:
        space, start, _ = endpoint(mapping)
        if width is None:
            raise Unsupported('Single-start allocation with unknown size')
        end = start + width
    if space in BITS and base not in {'BOOL', 'BIT'}:
        raise Unsupported('Nonboolean allocation in bit space')
    return dict(space=space, start=start, end_exclusive=end,
                unit='byte' if space in WORDS else 'bit',
                width_source='saved_range' if bounds else 'primitive_type',
                minimum_size=width,
                capacity_too_small=width is not None and width > end - start)


def check(path):
    p = Project(path)
    if p.kind != 'xdp':
        raise Unsupported('Address checker requires XDP')
    report = dict(project=p.identity(), allocations=[], overlaps=[], errors=[], unresolved=[],
                  limitations=['Saved ranges may be stale after declaration edits; native layout is not recomputed.',
                               'No instruction literals, subfields, HMI aliases, or cross-space hardware alias analysis.'])
    grouped = collections.defaultdict(list)
    for plc in p.plcs:
        for index, v in enumerate(p.variables(plc)):
            fields = [(key, v[key]) for key in ['mapping', 'anonymous'] if v[key].strip()]
            if not fields:
                report['unresolved'].append(dict(variable=v, reason='no_saved_mapping'))
            if len(fields) > 1:
                report['unresolved'].append(dict(variable=v, reason='both_explicit_and_anonymous_present'))
            for key, value in fields:
                try:
                    span = dict(variable=v, field=key, **allocation(value, v['type']))
                    if span['capacity_too_small']:
                        report['errors'].append(dict(variable=v, reason='saved_capacity_below_primitive_size'))
                    span['_id'] = index
                    grouped[plc, span['space']].append(span)
                except Unsupported:
                    report['unresolved'].append(dict(variable=v, field=key, reason='unsupported_address_or_size'))
    for group in grouped.values():
        active = []
        for item in sorted(group, key=lambda x: x['start']):
            active = [a for a in active if a['end_exclusive'] > item['start']]
            for other in active:
                if other['_id'] == item['_id']:
                    continue
                report['overlaps'].append(dict(plc=item['variable']['plc'], space=item['space'], unit=item['unit'],
                    a=other['variable'], b=item['variable'], start=max(other['start'], item['start']),
                    end_exclusive=min(other['end_exclusive'], item['end_exclusive'])))
            active.append(item)
            report['allocations'].append({k: v for k, v in item.items() if k != '_id'})
    code = 1 if report['errors'] or report['overlaps'] else 2 if report['unresolved'] else 0
    report['status'] = {0: 'no_overlap_in_parsed_saved_ranges', 1: 'issues_found', 2: 'incomplete'}[code]
    return report, code


def main():
    parser = arg_parser(__doc__)
    parser.add_argument('input')
    a = parser.parse_args()
    report, status = check(a.input)
    emit(report, a.output)
    return status


if __name__ == '__main__':
    sys.exit(run_cli(main))
