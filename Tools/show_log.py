#!/usr/bin/env python3
"""テスト結果(XML)から、名前に指定の文字を含むテストのログを表示する。 使い方: show_log.py <xml> <文字> [行数]"""
import sys, xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1]).getroot()
key = sys.argv[2]; limit = int(sys.argv[3]) if len(sys.argv) > 3 else 30
for tc in root.iter('test-case'):
    if key in tc.get('name'):
        out = tc.find('output')
        print('==', tc.get('result'), tc.get('name'))
        if out is not None and out.text: print('\n'.join(out.text.strip().split('\n')[:limit]))
