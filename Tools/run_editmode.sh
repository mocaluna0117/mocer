#!/bin/zsh
# EditMode（計算）テストをヘッドレスで実行する。
P=${RACE_PROJECT:-${0:A:h:h}}  # 省略時は、このスクリプトがあるプロジェクト
cd "$P"
mkdir -p Logs; rm -f Logs/editmode.xml
/Applications/Unity/Hub/Editor/6000.4.8f1/Unity.app/Contents/MacOS/Unity -batchmode -runTests -testPlatform EditMode -projectPath "$P" -testResults "$P/Logs/editmode.xml" -logFile "$P/Logs/editmode.log"
echo "editmode exit=$?"
grep -n "error CS" Logs/editmode.log | sort -u | head -20
RACE_XML="$P/Logs/editmode.xml" python3 - <<'PY'
import xml.etree.ElementTree as ET,os
p=os.environ['RACE_XML']
if os.path.exists(p):
    r=ET.parse(p).getroot(); print('EditMode',{k:r.get(k) for k in ('total','passed','failed','skipped','result')})
    for tc in r.iter('test-case'):
        if tc.get('result')!='Passed':
            print('  ',tc.get('result'),tc.get('name')); m=tc.find('failure/message'); print('     ',(m.text or '').strip()[:300] if m is not None else '')
else: print('EditMode: no result xml')
PY
