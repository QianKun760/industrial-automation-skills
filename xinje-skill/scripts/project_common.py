"""Read-only helpers for the observed ZIP-based XDP/XJP formats (stdlib only)."""
import argparse
import collections
import hashlib
import io
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET
import zipfile


class Unsupported(ValueError):
    pass


def sha(data):
    return hashlib.sha256(data).hexdigest()


def xml(data):
    # Do not silently repair text or reinterpret an unrecognised encoding.
    parser = ET.XMLParser(target=ET.TreeBuilder(insert_comments=True, insert_pis=True))
    if b'<!DOCTYPE' in data.upper() or b'<!ENTITY' in data.upper():
        raise Unsupported('DTD/entities are not supported')
    return ET.fromstring(data, parser=parser)


def xml_envelope(data):
    """Retain prolog/epilog comments, PIs and declaration attributes outside root."""
    depth = 0
    outside = []
    for event, node in ET.iterparse(io.BytesIO(data), events=('start', 'end', 'comment', 'pi')):
        if event == 'start':
            depth += 1
        elif event == 'end':
            depth -= 1
        elif depth == 0:
            outside.append([event, node.text])
    # The observed format is UTF-8. Other XML encodings remain structurally
    # inspectable, but comparison refuses an ambiguous envelope declaration.
    try:
        prefix = data.decode('utf-8-sig')
    except UnicodeError:
        raise Unsupported('Scope comparison of non-UTF8 XML envelopes is unsupported')
    declaration = re.match(r'^\s*<\?xml\s+(.*?)\?>', prefix, re.S)
    attrs = dict(re.findall(r'''([\w:]+)\s*=\s*["']([^"']*)["']''', declaration[1])) if declaration else {}
    return dict(declaration=attrs, outside_root=outside)


def json_read(data):
    def pairs(items):
        result = {}
        for k, v in items:
            if k in result:
                raise Unsupported('Duplicate JSON key')
            result[k] = v
        return result
    return json.loads(data.decode('utf-8-sig'), object_pairs_hook=pairs,
                      parse_constant=lambda v: (_ for _ in ()).throw(Unsupported('Nonfinite JSON')))


class Project:
    def __init__(self, path):
        self.path = Path(path).resolve()
        raw = self.path.read_bytes()
        self.sha256 = sha(raw)
        self.size = len(raw)
        self.members = {}
        self.metadata = {}
        with zipfile.ZipFile(io.BytesIO(raw), 'r') as z:
            self.comment_hash = sha(z.comment)
            self.order = [i.filename for i in z.infolist()]
            duplicates = [n for n, count in collections.Counter(self.order).items() if count > 1]
            if duplicates:
                raise Unsupported('Duplicate ZIP member names: ' + ', '.join(duplicates))
            if sum(i.file_size for i in z.infolist()) > 128 * 1024 * 1024:
                raise Unsupported('Expanded project exceeds 128 MiB; inspect separately')
            for i in z.infolist():
                self.members[i.filename] = z.read(i)  # validates CRC; never extracts
                self.metadata[i.filename] = [list(i.date_time), i.compress_type,
                                             i.external_attr, sha(i.extra), sha(i.comment)]
        self.plcs = sorted({n.rsplit('/', 1)[0] for n in self.members
                            if re.fullmatch(r'[^/]+/plcinfo\.xmd', n)})
        if 'prjinfo.xmd' in self.members and self.plcs:
            self.kind = 'xdp'
        elif 'ContextGroup/Context' in self.members and any(n.startswith('PageScreens/') for n in self.members):
            self.kind = 'xjp'
        else:
            raise Unsupported('Unrecognised project structure; no extension-based guessing')

    def identity(self):
        return dict(path=str(self.path), sha256=self.sha256, bytes=self.size, kind=self.kind)

    def root(self, name):
        if name not in self.members:
            raise Unsupported('Required member missing: ' + name)
        return xml(self.members[name])

    def variables(self, plc):
        r = self.root(plc + '/globalvartablelist.xmd')
        if r.tag != 'SerialGlobalVarTable' or r.find('GlobalVarTableList') is None:
            raise Unsupported('Unknown global variable table schema')
        result = []
        for table in r.findall('./GlobalVarTableList/GVT'):
            for v in table.findall('./GlobalVars/VarDataInfo'):
                b = v.find('BaseInfo')
                if b is None or not b.findtext('VarName') or not b.findtext('VarType'):
                    raise Unsupported('Global declaration missing name/type')
                result.append(dict(plc=plc, table=table.findtext('GVTName', ''),
                                   name=b.findtext('VarName'), type=b.findtext('VarType'),
                                   mapping=b.findtext('VarMap', ''),
                                   anonymous=b.findtext('VarAnonMapAddr', ''),
                                   system=b.findtext('IsSysVar') == 'true'))
        return result

    def pous(self, plc):
        r = self.root(plc + '/poulist.xmd')
        if r.tag != 'SerialPOU':
            raise Unsupported('Unknown POU schema')
        result = []
        for group in ['POUList', 'STPOUList', 'EncryPOUList']:
            for p in r.findall('./' + group + '/*'):
                if not p.findtext('Name'):
                    raise Unsupported('POU missing name')
                declarations = []
                for v in p.findall('./ParamVars/VarDataInfo'):
                    declarations.append(dict(name=v.findtext('BaseInfo/VarName', ''),
                                             type=v.findtext('BaseInfo/VarType', ''),
                                             storage=v.findtext('BaseInfo/VarClassify', '')))
                result.append(dict(name=p.findtext('Name'), language=p.findtext('Language', ''),
                                   declarations=declarations,
                                   layout_hash=sha(encoded(declarations)),
                                   declaration_hash=sha(encoded(element_value(p.find('ParamVars')))),
                                   source_hash=sha((p.findtext('SourceCode', '')).encode('utf-8')),
                                   encrypted=group == 'EncryPOUList'))
        return result

    def structs(self, plc):
        r = self.root(plc + '/usertypelist.xmd')
        if r.tag != 'SerialUserTypeList':
            raise Unsupported('Unknown user type schema')
        result = []
        for t in r.findall('.//UserStructTypeInfo/TypeInfo'):
            result.append(dict(name=t.findtext('TypeName', ''),
                               declaration_hash=sha(encoded(element_value(t.find('Members')))),
                               members=[dict(name=m.findtext('MemberName', ''), type=m.findtext('MemberType', ''))
                                        for m in t.findall('./Members/MemberInfoStruct')]))
        return result


def tag_name(tag):
    if tag is ET.Comment:
        return '#comment'
    if tag is ET.ProcessingInstruction:
        return '#processing-instruction'
    return str(tag)


def meaningful(text):
    return text if text and text.strip() else ''


def element_value(e):
    if e is None:
        return None
    return [tag_name(e.tag), dict(sorted(e.attrib.items())), meaningful(e.text),
            [[element_value(c), meaningful(c.tail)] for c in e]]


def encoded(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode('utf-8')


def arg_parser(description):
    p = argparse.ArgumentParser(description=description)
    p.add_argument('--output', type=Path, help='Create a new JSON report; never overwrite existing files')
    return p


def emit(report, output):
    result = json.dumps(report, ensure_ascii=False, indent=2) + '\n'
    if output:
        # Exclusive creation protects inputs, backups, and previous reports equally.
        with output.open('x', encoding='utf-8') as f:
            f.write(result)
    else:
        sys.stdout.write(result)


def run_cli(function):
    if hasattr(sys.stdout, 'reconfigure'):
        sys.stdout.reconfigure(encoding='utf-8')
    try:
        return function()
    except (OSError, ValueError, KeyError, TypeError, ET.ParseError, zipfile.BadZipFile,
            RuntimeError, NotImplementedError, AttributeError) as e:
        # Exception messages can contain project text, so expose the category only.
        sys.stderr.write(json.dumps(dict(status='incomplete', error_type=type(e).__name__,
                                        message='Input/schema/output failed; inputs were not modified.'),
                                   ensure_ascii=False) + '\n')
        return 2
