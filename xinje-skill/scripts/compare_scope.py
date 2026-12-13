"""Compare member bytes and XML/JSON structure, with optional explicit scope policy."""
import collections
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from project_common import (Project, Unsupported, arg_parser, element_value, emit, encoded,
                            json_read, meaningful, run_cli, sha, tag_name, xml, xml_envelope)


MISSING = object()


def summary(value):
    if value is MISSING:
        return dict(present=False)
    data = encoded(value)
    return dict(present=True, type=type(value).__name__, encoded_bytes=len(data), sha256=sha(data))


def token(s):
    return str(s).replace('~', '~0').replace('/', '~1')


def children(e):
    # Use semantic IDs only when unique; otherwise preserve sibling positions.
    candidates = []
    for c in e:
        name = tag_name(c.tag)
        marker = None
        for key in ['Name', 'BaseInfo/VarName', 'GVTName', 'TypeName', 'UserStructListTableName']:
            value = c.findtext(key)
            if value:
                marker = f'{name}[{key.split("/")[-1]}={token(value)}]'
                break
        candidates.append((c, name, marker))
    totals = collections.Counter(n for _, n, _ in candidates)
    markers = collections.Counter(m for _, _, m in candidates if m)
    seen = collections.Counter()
    result = {}
    for c, name, marker in candidates:
        seen[name] += 1
        key = marker if marker and markers[marker] == 1 else name if totals[name] == 1 else f'{name}[{seen[name]}]'
        result[key] = c
    return result


def difference(a, b, path=''):
    if type(a) is not type(b):
        yield path or '/', a, b
    elif isinstance(a, dict):
        for k in sorted(set(a) | set(b)):
            p = path + '/' + token(k)
            if k not in a or k not in b:
                yield p, a.get(k, MISSING), b.get(k, MISSING)
            else:
                yield from difference(a[k], b[k], p)
    elif isinstance(a, list):
        for i in range(max(len(a), len(b))):
            p = path + '/' + str(i)
            if i >= len(a) or i >= len(b):
                yield p, a[i] if i < len(a) else MISSING, b[i] if i < len(b) else MISSING
            else:
                yield from difference(a[i], b[i], p)
    elif a != b:
        yield path or '/', a, b


def xml_difference(a, b, path=None):
    path = path or '/' + tag_name(a.tag)
    if a.tag != b.tag:
        yield path, element_value(a), element_value(b)
        return
    for key in sorted(set(a.attrib) | set(b.attrib)):
        if a.attrib.get(key, MISSING) != b.attrib.get(key, MISSING):
            yield path + '/@' + token(key), a.attrib.get(key, MISSING), b.attrib.get(key, MISSING)
    if meaningful(a.text) != meaningful(b.text):
        yield path, meaningful(a.text), meaningful(b.text)
    ac, bc = children(a), children(b)
    # Reordering meaningful siblings can affect declaration layout or execution.
    if list(ac) != list(bc) and set(ac) == set(bc):
        yield path + '/#order', list(ac), list(bc)
    for key in sorted(set(ac) | set(bc)):
        p = path + '/' + key
        if key not in ac or key not in bc:
            yield p, element_value(ac[key]) if key in ac else MISSING, element_value(bc[key]) if key in bc else MISSING
        else:
            yield from xml_difference(ac[key], bc[key], p)
            if meaningful(ac[key].tail) != meaningful(bc[key].tail):
                yield p + '/#tail', meaningful(ac[key].tail), meaningful(bc[key].tail)


def xml_file_difference(old, new):
    a, b = xml(old), xml(new)
    yield from xml_difference(a, b)
    yield from difference(xml_envelope(old), xml_envelope(new), '/#document')


def base_type(t):
    return re.sub(r'\[.*$', '', t).rstrip('*').strip()


def layout_definitions(project, plc):
    definitions = {}
    for pou in project.pous(plc):
        definitions[pou['name']] = dict(hash=pou['layout_hash'],
                                       dependencies={base_type(v['type']) for v in pou['declarations']})
    for struct in project.structs(plc):
        definitions[struct['name']] = dict(hash=struct['declaration_hash'],
                                          dependencies={base_type(v['type']) for v in struct['members']})
    return definitions


def layout_review(before, after):
    result = []
    if before.kind != 'xdp' or after.kind != 'xdp':
        return result
    for plc in sorted(set(before.plcs) | set(after.plcs)):
        a = layout_definitions(before, plc) if plc in before.plcs else {}
        b = layout_definitions(after, plc) if plc in after.plcs else {}
        changed = {k for k in set(a) | set(b) if a.get(k, {}).get('hash') != b.get(k, {}).get('hash')}
        if not changed:
            continue
        affected = set(changed)
        while True:
            expanded = affected | {k for definitions in [a, b] for k, d in definitions.items()
                                   if d['dependencies'] & affected}
            if expanded == affected:
                break
            affected = expanded
        instances = []
        for label, project in [('before', before), ('after', after)]:
            if plc in project.plcs:
                for v in project.variables(plc):
                    if base_type(v['type']) in affected:
                        instances.append(dict(side=label, **v))
        result.append(dict(plc=plc, changed_declarations=sorted(changed), affected_types=sorted(affected),
                           global_instances=instances, native_layout_review_required=True))
    return result


def validate_policy(policy):
    if policy is None:
        return
    if not isinstance(policy, dict) or set(policy) - {'allow', 'allow_added', 'allow_removed'}:
        raise Unsupported('Unknown policy fields')
    allow = policy.get('allow', {})
    if not isinstance(allow, dict):
        raise Unsupported('allow must be a mapping')
    for member, paths in allow.items():
        if not isinstance(member, str) or not isinstance(paths, list) or not all(
                isinstance(p, str) and p.startswith('/') and (p == '/' or not p.endswith('/')) for p in paths):
            raise Unsupported('Malformed allowed paths')
    for key in ['allow_added', 'allow_removed']:
        if not isinstance(policy.get(key, []), list) or not all(isinstance(s, str) for s in policy.get(key, [])):
            raise Unsupported('Malformed member list')


def compare(before, after, policy=None, max_diffs=1000):
    validate_policy(policy)
    if max_diffs < 1:
        raise Unsupported('max_diffs must be positive')
    a, b = Project(before), Project(after)
    if a.kind != b.kind:
        raise Unsupported('Different project kinds')
    na, nb = set(a.members), set(b.members)
    report = dict(before=a.identity(), after=b.identity(), added=sorted(nb - na), removed=sorted(na - nb),
                  changed=[], differences=[], violations=[], truncated=False, parse_errors=[],
                  container_metadata=dict(order_changed=a.order != b.order,
                     archive_comment_changed=a.comment_hash != b.comment_hash,
                     member_metadata_changed=sorted(n for n in na & nb if a.metadata[n] != b.metadata[n])),
                  limitations=['Scope policy evaluates member content, not ZIP container metadata.',
                               'XML whitespace-only indentation and JSON object key order are ignored.'])
    for name in sorted(na & nb):
        old, new = a.members[name], b.members[name]
        if old == new:
            continue
        report['changed'].append(dict(member=name, before_sha256=sha(old), after_sha256=sha(new)))
        try:
            if name.endswith(('.xmd', '.xml')) and old.strip() and new.strip():
                diffs = xml_file_difference(old, new)
            elif a.kind == 'xjp' and (name.startswith('PageScreens/') or name in ['ContextGroup/Context', 'PagesGroup/Pages']):
                diffs = difference(json_read(old), json_read(new))
            else:
                diffs = iter([('/', sha(old), sha(new))])
            for path, av, bv in diffs:
                if len(report['differences']) >= max_diffs:
                    report['truncated'] = True
                    break
                item = dict(member=name, path=path, before=summary(av), after=summary(bv))
                report['differences'].append(item)
                if policy is not None:
                    permitted = any(prefix == '/' or path == prefix or path.startswith(prefix + '/')
                                    for prefix in policy.get('allow', {}).get(name, []))
                    if not permitted:
                        report['violations'].append(dict(member=name, path=path, reason='outside_allowed_paths'))
        except (ValueError, TypeError, KeyError, ET.ParseError) as e:
            report['parse_errors'].append(dict(member=name, error_type=type(e).__name__))
    if policy is not None:
        for field, rule in [('added', 'allow_added'), ('removed', 'allow_removed')]:
            for name in report[field]:
                if name not in policy.get(rule, []):
                    report['violations'].append(dict(member=name, reason='unapproved_' + field))
    report['layout_review'] = layout_review(a, b)
    incomplete = bool(report['parse_errors'] or report['truncated'])
    report['scope_verdict'] = ('incomplete' if incomplete else 'not_evaluated' if policy is None
                               else 'outside_scope' if report['violations'] else 'within_content_policy')
    code = 2 if incomplete else 1 if report['violations'] else 0
    return report, code


def main():
    parser = arg_parser(__doc__)
    parser.add_argument('before')
    parser.add_argument('after')
    parser.add_argument('--policy', type=Path)
    parser.add_argument('--max-diffs', type=int, default=1000)
    a = parser.parse_args()
    policy = json_read(a.policy.read_bytes()) if a.policy else None
    report, status = compare(a.before, a.after, policy, a.max_diffs)
    emit(report, a.output)
    return status


if __name__ == '__main__':
    sys.exit(run_cli(main))
