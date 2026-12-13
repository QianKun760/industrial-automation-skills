"""Offline inventory and container/XML/JSON integrity inspection."""
import collections
import sys
import xml.etree.ElementTree as ET
from project_common import Project, arg_parser, emit, json_read, run_cli, sha, xml


def references(value, path=''):
    if isinstance(value, dict):
        if isinstance(value.get('VarInfo'), dict):
            info = value['VarInfo']
            yield dict(path=path + '/VarInfo', raw={k: info[k] for k in
                       ['DevId', 'DBId', 'StaNo', 'RegType', 'Addr', 'Addr2', 'Count', 'DataType', 'DataFmt'] if k in info})
        for k, v in value.items():
            yield from references(v, path + '/' + k)
    elif isinstance(value, list):
        for i, v in enumerate(value):
            yield from references(v, path + '/' + str(i))


def inspect(path):
    p = Project(path)
    report = dict(project=p.identity(), members=[dict(name=n, bytes=len(b), sha256=sha(b))
                                                for n, b in p.members.items()], errors=[], empty_xml=[])
    if p.kind == 'xdp':
        for n, b in p.members.items():
            if n.endswith(('.xmd', '.xml')):
                if not b.strip():
                    report['empty_xml'].append(n)
                    continue
                try:
                    xml(b)
                except (ValueError, ET.ParseError) as e:
                    # Inventory still records all other members; do not hide a failed member.
                    report['errors'].append(dict(member=n, error_type=type(e).__name__))
        prj = p.root('prjinfo.xmd')
        report['project_versions'] = {k: prj.findtext(k) for k in ['XDPProVer', 'FileVersion', 'PLCCount']}
        report['plcs'] = []
        for plc in p.plcs:
            try:
                r = p.root(plc + '/plcinfo.xmd')
                report['plcs'].append(dict(plc=plc,
                    model=r.findtext('./VerInfo/SelInfo/ModelName'),
                    serial=r.findtext('./VerInfo/SelInfo/SerialName'),
                    saved_by=r.findtext('./Info/XDPProVersion'),
                    firmware=r.findtext('./VerInfo/FWInfo/CurFWVerMes'),
                    variables=p.variables(plc), pous=p.pous(plc), structs=p.structs(plc)))
            except (ValueError, KeyError, TypeError) as e:
                report['errors'].append(dict(plc=plc, error_type=type(e).__name__))
        report['limitations'] = ['Not a compiler, ST bounds proof, or native schema validator.',
                                 'Encrypted POU internals are not inspected.']
    else:
        context = json_read(p.members['ContextGroup/Context'])
        report['context_parsed'] = isinstance(context, dict)
        report['pages'] = []
        for n, b in p.members.items():
            if not n.startswith('PageScreens/') or n.endswith('/'):
                continue
            try:
                page = json_read(b)
                if not isinstance(page.get('shapes'), list):
                    raise ValueError('Unknown page schema')
                ctrls = page['shapes']
                report['pages'].append(dict(member=n, name=page.get('WinName'),
                    control_count=len(ctrls), control_types=dict(collections.Counter(s.get('$type', '') for s in ctrls)),
                    controls=[dict(name=s.get('Property', {}).get('CtrlName'), type=s.get('$type'),
                                   references=list(references(s))) for s in ctrls]))
            except (ValueError, KeyError, TypeError, AttributeError) as e:
                report['errors'].append(dict(member=n, error_type=type(e).__name__))
        report['limitations'] = ['Page VarInfo is raw driver-specific data, not a resolved PLC mapping.',
                                 'Context-only references and binary resources are not schema validated.']
    report['status'] = 'issues_found' if report['errors'] else 'completed'
    return report, 1 if report['errors'] else 0


def main():
    parser = arg_parser(__doc__)
    parser.add_argument('input')
    a = parser.parse_args()
    report, status = inspect(a.input)
    emit(report, a.output)
    return status


if __name__ == '__main__':
    sys.exit(run_cli(main))
