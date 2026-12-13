"""Temporary-fixture regressions: observable safety and coverage properties."""
import copy
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import warnings
import xml.etree.ElementTree as ET
import zipfile
from check_addresses import allocation, check
from compare_scope import compare
from inspect_project import inspect
from project_common import Project, Unsupported, sha


def fixture(path, variables, main_extra=False, range_end=125):
    g = ET.Element('SerialGlobalVarTable')
    rows = ET.SubElement(ET.SubElement(g, 'GlobalVarTableList'), 'GVT')
    ET.SubElement(rows, 'GVTName').text = 'test'
    rows = ET.SubElement(rows, 'GlobalVars')
    for name, typename, mapping in variables:
        base = ET.SubElement(ET.SubElement(rows, 'VarDataInfo'), 'BaseInfo')
        for k, v in [('VarName', name), ('VarType', typename), ('VarMap', mapping)]:
            ET.SubElement(base, k).text = v
    root = ET.Element('SerialPOU')
    p = ET.SubElement(ET.SubElement(root, 'STPOUList'), 'POUInfo')
    ET.SubElement(p, 'Name').text = 'Main'
    ET.SubElement(p, 'Language').text = 'ST'
    params = ET.SubElement(p, 'ParamVars')
    for name, typename in [('index', 'INT')] + ([('extra', 'BOOL')] if main_extra else []):
        b = ET.SubElement(ET.SubElement(params, 'VarDataInfo'), 'BaseInfo')
        for k, v in [('VarName', name), ('VarType', typename), ('VarClassify', 'VAR')]:
            ET.SubElement(b, k).text = v
    ET.SubElement(p, 'SourceCode').text = 'index := 0;'
    ET.SubElement(p, 'ResultCode').text = 'compiled'
    members = {'prjinfo.xmd': b'<SeriableXDPProject><PLCCount>1</PLCCount></SeriableXDPProject>',
               'plc1/plcinfo.xmd': b'<SeriablePLCInfo><VerInfo><SelInfo><ModelName>TEST</ModelName></SelInfo></VerInfo></SeriablePLCInfo>',
               'plc1/globalvartablelist.xmd': ET.tostring(g), 'plc1/poulist.xmd': ET.tostring(root),
               'plc1/usertypelist.xmd': b'<SerialUserTypeList><UserTypeTableList/></SerialUserTypeList>',
               'plc1/empty.xmd': b'', 'plc1/config.xml': b'<Config><value>1</value></Config>'}
    write_zip(path, members)
    return members


def write_zip(path, members):
    with zipfile.ZipFile(path, 'w', compression=zipfile.ZIP_DEFLATED) as z:
        for k, v in members.items():
            z.writestr(k, v)


class Checks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.a, self.b = self.root / 'a.xdp', self.root / 'b.xdp'

    def tearDown(self):
        self.temp.cleanup()

    def test_byte_and_bit_units(self):
        fixture(self.a, [('low', 'BOOL', 'D10L'), ('high', 'BOOL', 'D10H'),
                         ('m', 'BIT', 'M10'), ('sm', 'BIT', 'SM10')])
        report, code = check(self.a)
        self.assertEqual(code, 0)
        self.assertEqual(len(report['allocations']), 4)
        self.assertEqual(allocation('D10H', 'LREAL')['end_exclusive'], 29)

    def test_lreal_overlaps_next_word(self):
        fixture(self.a, [('speed', 'LREAL', 'D10'), ('next', 'INT', 'D13')])
        report, code = check(self.a)
        self.assertEqual(code, 1)
        self.assertEqual([(o['start'], o['end_exclusive']) for o in report['overlaps']], [(26, 28)])

    def test_saved_instance_growth(self):
        fixture(self.a, [('instance', 'Main', '[D100,D126]'), ('next', 'OtherFB', '[D126,D130]')])
        report, code = check(self.a)
        self.assertEqual(code, 1)
        self.assertEqual(report['overlaps'][0]['start'], 252)
        self.assertEqual(report['overlaps'][0]['end_exclusive'], 254)

    def test_primitive_range_capacity(self):
        fixture(self.a, [('short', 'LREAL', '[D10,D11]')])
        report, code = check(self.a)
        self.assertEqual(code, 1)
        self.assertEqual(len(report['errors']), 1)
        self.assertEqual(allocation('[D10L,D14L]', 'BOOL[9]')['end_exclusive'], 29)
        self.assertEqual(allocation('HD10', 'INT[2,3]')['end_exclusive'], 32)

    def test_unresolved_does_not_pass(self):
        fixture(self.a, [('p', 'PrivateFB', 'D10'), ('io', 'BIT', 'X10'), ('none', 'INT', '')])
        report, code = check(self.a)
        self.assertEqual(code, 2)
        self.assertEqual(len(report['unresolved']), 3)

    def test_scope_policy_and_extra_edit(self):
        original = fixture(self.a, [('a', 'INT', 'D1')])
        changed = copy.deepcopy(original)
        changed['plc1/poulist.xmd'] = changed['plc1/poulist.xmd'].replace(b'index := 0;', b'index := 1;')
        write_zip(self.b, changed)
        policy = {'allow': {'plc1/poulist.xmd': ['/SerialPOU/STPOUList/POUInfo[Name=Main]/SourceCode']}}
        report, code = compare(self.a, self.b, policy)
        self.assertEqual(code, 0)
        self.assertEqual(report['scope_verdict'], 'within_content_policy')
        changed['plc1/config.xml'] = b'<Config><value>2</value></Config>'
        write_zip(self.b, changed)
        report, code = compare(self.a, self.b, policy)
        self.assertEqual(code, 1)
        self.assertEqual(report['violations'][0]['member'], 'plc1/config.xml')

    def test_declaration_change_with_unchanged_mapping(self):
        variables = [('instance', 'Main', '[D100,D125]')]
        fixture(self.a, variables)
        fixture(self.b, variables, main_extra=True)
        report, code = compare(self.a, self.b)
        self.assertEqual(code, 0)
        self.assertEqual(report['scope_verdict'], 'not_evaluated')
        review = report['layout_review'][0]
        self.assertTrue(review['native_layout_review_required'])
        self.assertIn('Main', review['changed_declarations'])
        self.assertEqual({v['name'] for v in review['global_instances']}, {'instance'})

    def test_transitive_struct_dependencies(self):
        original = fixture(self.a, [('instance', 'Main', '[D100,D125]')])
        original['plc1/poulist.xmd'] = original['plc1/poulist.xmd'].replace(b'<VarType>INT</VarType>', b'<VarType>Payload[2]</VarType>')
        original['plc1/usertypelist.xmd'] = b'<SerialUserTypeList><UserStructTypeInfo><TypeInfo><TypeName>Payload</TypeName><Members><MemberInfoStruct><MemberName>a</MemberName><MemberType>INT</MemberType></MemberInfoStruct></Members></TypeInfo></UserStructTypeInfo></SerialUserTypeList>'
        write_zip(self.a, original)
        new = dict(original)
        new['plc1/usertypelist.xmd'] = new['plc1/usertypelist.xmd'].replace(b'>INT<', b'>DINT<')
        write_zip(self.b, new)
        report, _ = compare(self.a, self.b)
        self.assertEqual(report['layout_review'][0]['affected_types'], ['Main', 'Payload'])

    def test_scope_truncation_and_additions(self):
        members = fixture(self.a, [])
        new = dict(members, **{'extra.bin': b'new'})
        new['plc1/config.xml'] = b'<Config><value>2</value><more>3</more></Config>'
        write_zip(self.b, new)
        report, code = compare(self.a, self.b, {}, max_diffs=1)
        self.assertEqual(code, 2)
        self.assertTrue(report['truncated'])
        self.assertTrue(any(v['reason'] == 'unapproved_added' for v in report['violations']))

    def test_xml_document_envelope_is_not_silently_ignored(self):
        members = fixture(self.a, [])
        new = dict(members)
        new['plc1/config.xml'] = b'<?xml version="1.0"?><!--extra--><Config><value>1</value></Config>'
        write_zip(self.b, new)
        report, code = compare(self.a, self.b, {})
        self.assertEqual(code, 1)
        self.assertTrue(any(d['path'].startswith('/#document') for d in report['differences']))

    def test_hmi_inventory_and_color_scope(self):
        members = {'ContextGroup/Context': b'{"Password":"do-not-echo"}',
                   'PageScreens/1': json.dumps({'WinName': 'test', 'shapes': [
                       {'$type': 'Button', 'Property': {'CtrlName': 'C1', 'Keys': [0, 1],
                        'ReadVar': {'VarInfo': {'Addr': 10, 'Addr2': 8, 'Count': 1}}}}]}).encode()}
        write_zip(self.a, members)
        report, code = inspect(self.a)
        self.assertEqual(code, 0)
        self.assertNotIn('do-not-echo', json.dumps(report))
        self.assertEqual(report['pages'][0]['controls'][0]['references'][0]['raw']['Addr2'], 8)
        page = json.loads(members['PageScreens/1'])
        page['shapes'][0]['Property']['Keys'] = [3, 4]
        members['PageScreens/1'] = json.dumps(page).encode()
        write_zip(self.b, members)
        report, code = compare(self.a, self.b, {'allow': {'PageScreens/1': ['/shapes/0/Property/Keys']}})
        self.assertEqual(code, 0)
        self.assertEqual(len(report['differences']), 2)

    def test_inspect_empty_and_malformed_xml(self):
        members = fixture(self.a, [])
        report, code = inspect(self.a)
        self.assertEqual(code, 0)
        self.assertEqual(report['empty_xml'], ['plc1/empty.xmd'])
        members['plc1/config.xml'] = b'<bad>'
        write_zip(self.b, members)
        report, code = inspect(self.b)
        self.assertEqual(code, 1)
        self.assertTrue(report['errors'])
        report, code = compare(self.a, self.b)
        self.assertEqual(code, 2)

    def test_duplicate_archive_fails_closed(self):
        members = fixture(self.a, [])
        with warnings.catch_warnings():
            warnings.simplefilter('ignore')
            with zipfile.ZipFile(self.a, 'a') as z:
                z.writestr('prjinfo.xmd', members['prjinfo.xmd'])
        with self.assertRaises(Unsupported):
            Project(self.a)

    def test_source_and_existing_report_never_overwritten(self):
        fixture(self.a, [('a', 'INT', 'D1')])
        before = self.a.read_bytes()
        scripts = Path(__file__).parent
        output = self.root / 'report.json'
        output.write_text('keep', encoding='utf-8')
        for script in ['inspect_project.py', 'check_addresses.py']:
            result = subprocess.run([sys.executable, str(scripts / script), str(self.a), '--output', str(self.a)],
                                    capture_output=True)
            self.assertEqual(result.returncode, 2)
            self.assertEqual(self.a.read_bytes(), before)
        result = subprocess.run([sys.executable, str(scripts / 'compare_scope.py'), str(self.a), str(self.a),
                                 '--output', str(output)], capture_output=True)
        self.assertEqual(result.returncode, 2)
        self.assertEqual(output.read_text(encoding='utf-8'), 'keep')
        self.assertEqual(sha(self.a.read_bytes()), sha(before))


if __name__ == '__main__':
    unittest.main(verbosity=2)
