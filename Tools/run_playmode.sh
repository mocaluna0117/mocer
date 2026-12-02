#!/bin/zsh
# PlayModeシナリオテストをヘッドレスで実行し、結果の要約を表示する。
# 対象プロジェクトは環境変数 RACE_PROJECT で変えられる（省略時は本体）。
P=${RACE_PROJECT:-${0:A:h:h}}  # 省略時は、このスクリプトがあるプロジェクト
cd "$P"
mkdir -p Logs; rm -f Logs/playmode.xml
# 環境変数 RACE_FILTER に名前の一部（正規表現）を入れると、そのテストだけ実行する
FILTER_ARGS=()
if [ -n "$RACE_FILTER" ]; then FILTER_ARGS=(-testFilter "$RACE_FILTER"); fi
/Applications/Unity/Hub/Editor/6000.4.8f1/Unity.app/Contents/MacOS/Unity -batchmode -runTests -testPlatform PlayMode -projectPath "$P" -testResults "$P/Logs/playmode.xml" -logFile "$P/Logs/playmode.log" "${FILTER_ARGS[@]}"
echo "exit=$?"
grep -n "error CS" Logs/playmode.log | sort -u | head -20
RACE_XML="$P/Logs/playmode.xml" python3 - <<'PY'
import xml.etree.ElementTree as ET,os
p=os.environ['RACE_XML']
if not os.path.exists(p):
    print('no result xml')
else:
    r=ET.parse(p).getroot()
    print({k:r.get(k) for k in ('total','passed','failed','skipped','result')})
    for tc in r.iter('test-case'):
        print('==',tc.get('result'),tc.get('name'))
        m=tc.find('failure/message')
        if m is not None: print('   FAIL:',(m.text or '').strip()[:500])
        o=tc.find('output')
        if o is not None and o.text: print(o.text.strip())
PY
