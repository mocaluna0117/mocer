# 車の見た目とスターターの人（素材の調べ）

2026-12-05 に調べた。ユーザーの決めたこと: 「一旦無料のものだけでお願いします。リリースできそうなくらい完成してきたら、有料も候補です」。

## 条件

- 値段が 0
- **売るゲームの中に入れて使ってよい**ライセンス。使えるのは CC0（パブリックドメイン）・MIT・CC-BY（作者の名前をクレジットに載せる）・Unity Asset Store の無料素材（標準の EULA）・ゲームでの商用利用を認める「ロイヤリティフリー」。使えないのは、非商用（CC-BY-NC など）・個人利用だけ・報道用（Editorial）・改変禁止（CC-BY-ND。ホイールを分ける・色を変えるなどの手直しが要るため）・ライセンスが書いていないもの
- **実在の車のまねでないこと**（名前を変えてあっても、見た目が実在の車ならだめ）。ストアのライセンスは、どれも「商標（メーカー名・車の形など）の権利は含まない」と書いてある（Sketchfab: 「Licensor does not grant any right or make any warranty with regard to the use of names, people, trademarks」、Unity Asset Store EULA 7 節: 「This EULA does not grant END-USER any rights in connection with any trademarks」）
- Unity で読める形式（FBX・glTF/GLB・OBJ）。この Mac に Blender は入っていない

## 車（6 台）

**わかったこと: 無料で、本物らしく、架空のデザインで、日本車らしい車は、6 台ぶんはそろわない。** 無料の「JDM」（日本車）の本物らしいモデルは、ほとんどが実在の車に別の名前を付けたもの（R34 スカイライン・AE86・A80 スープラ・AW11 MR2 などに見える）。

### 候補（ライセンスは Sketchfab の公開 API で確かめた）

| 車 | 候補 | 作者 | ライセンス | 三角形の数 | 本物らしさ | メモ |
| --- | --- | --- | --- | --- | --- | --- |
| Oboro GT（FR の GT） | [Generic Sport Coupé Car](https://sketchfab.com/3d-models/820a13c4831c41959ce75e6c2014e882) | mmcworks | CC-BY（クレジットが要る） | 約 11.4 万 | 3 / 5 | 長いボンネットの架空の GT。説明に「.FBX with embedded textures maps」。ホイールが分かれているかは未確認 |
| Ikazuchi 4WD（4 ドアのセダン） | [Generic Sedan Car](https://sketchfab.com/3d-models/58c33766470d46e7b2aed542650494e5) | mmcworks | CC-BY（クレジットが要る） | 約 11.3 万 | 3 / 5 | 「Separated parts」（部品が分かれている）。ふつうのセダンなので、ラリー風にするには部品（ウイング・泥よけなど）を足す |
| Hibari MR（ミッドシップ） | [2025 Fumi SC](https://sketchfab.com/3d-models/2b0b5ca528a04b2ca43220da0e901381) | ReaIT3STAR | Sketchfab の Free Standard（商用可・クレジット不要） | 約 8.2 万 | 3 / 5 | 作者の説明「A mid-engined, modern japanese sports car」。タグに `fictional` |
| Kaze 200T・Tsumuji 16V・Kogarashi S | 本物らしい無料の候補は見つからなかった | — | — | — | — | 有料の段階で探す |

形の手本・ふつうの車の候補（質を 6 台でそろえたいとき）:

- [Generic passenger car pack](https://sketchfab.com/3d-models/20f9af9b8a404d5cb022ac6fe87f21f5)（comrade1280、CC-BY、10 台・1 台 6〜8 千三角形、本物らしさ 2 / 5。作者「All cars are bearing minimum to none similarities to real life cars」）。クーペ・ハッチバック・セダン・スポーツはあるが、ロードスターはない
- 絵のような（リアルではない）CC0 のセット: [Kenney Car Kit](https://kenney.nl/assets/car-kit)・[Quaternius LowPoly Cars](https://quaternius.itch.io/lowpoly-cars)・[rgsdev Free Low Poly Vehicles Pack](https://rgsdev.itch.io/free-low-poly-vehicles-pack)（ロードスターあり・ホイールが分かれている）

使えないとわかったもの: JDM Sport '99・Tiara GT '83・Kiri '86・Azura・Toyama XR・jeandiz の JDM drift car・MaG80・Roadster '00（どれも実在の車のまね）、ほかのゲームから抜き出したモデル、CC-BY-SA のもの。

### ストアごとのライセンスのメモ

- **Sketchfab**: CC0「Credit is not mandatory. Commercial use is allowed.」、CC-BY は作者の名前が要る、CC-BY-ND は「Modified versions can not be distributed.」（使えない）、Standard ライセンスは「the primary value of the Licensed Work lies with the Licensed Material itself」の使い方（素材そのものを売るなど）を禁じる。ダウンロードには Sketchfab のアカウント（無料）が要る
- **Unity Asset Store**（<https://unity.com/legal/as-terms>）: 2.2.1 で、ゲームに組み込んで配ることを認めている
- **Fab**（Epic）: 要約に「usage is not limited to Unreal Engine」とあるが、全文は読めていない。調べた候補のページでは条件が「-」だったので、同じモデルは Sketchfab から取る
- **TurboSquid・CGTrader**: 無料でもライセンスはロイヤリティフリーで商用可。ただし実在の商標は含まない。個々のモデルは調べられていない（自動の取得が止められた）

## スターターの人

| 候補 | ライセンス | 本物らしさ | メモ |
| --- | --- | --- | --- |
| **[Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox)**（いちばん現実的。**これに決めて入れた**） | **MIT**（GitHub で確かめた。README「12/2020: Updated license to MIT.」）。クレジットに MIT の表示を入れる | 3 / 5 | 115 人の人のモデル。顔は実在の人ではない（論文「generic humans that do not exist in reality」）。骨組み（リグ）付きの FBX、約 1 万三角形。スターター向きの服: `Female_Adult_05`（ジャケットとジーンズ）・`Pilot_Female_01`（白いシャツと黒いズボン）。腕の動き（応援・手を振る・かがむなど 326 の動き）も MIT で付いている。2010 年ごろの作りで、髪は板状。取り込むときの注意: 付いてくる取り込みの修正スクリプトはフォルダを絞らずに全部のモデルに効くので、そのまま入れない。リポジトリは約 4GB なので 1 人ぶんのフォルダだけ取る |
| MakeHuman 1.2 | 素材のライセンスは CC0（一部の髪・服は CC-BY） | 2 / 5 | 自分で顔や体を作れるアプリ（Mac 版あり。この Mac で動くかは未確認）。ゲーム用の骨組みで FBX に書き出せる |
| Epic MetaHuman | 2025 年の更新で「どのゲームエンジンでも使える」（細かい条件は未確認） | 5 / 5 | とても本物らしいが、Unreal Engine を入れて書き出す必要があり、三角形が多く、手間がとても大きい |
| Mixamo（Adobe） | 商用のゲームで使える（素のファイルを配るのはだめ。Adobe の公式の説明は自動では読めなかった） | 不明 | 動き（アニメーション）の素材として使える |

本当に「美人な感じの」本物らしい人は、無料では難しい（Rocketbox は顔のある、ふつうの本物らしさ）。有料の段階で、もう一度探す。

**決まったこと（2026-12-05）**: ユーザーが「女性のモデルはそれでいいと思います」（Rocketbox で OK）→ 服は Claude が 2 人の候補から `Female_Adult_05` を選んで入れた（`Assets/Mocer/ThirdParty/Rocketbox/`）。

- 入れたもの: `Female_Adult_05.fbx`（約 8,300 三角形、骨 80 本）と、画像 5 枚（体と頭の色は 2048 の JPEG、法線マップと髪は 1024 の PNG。元は 2048 の TGA で 1 枚 12〜17MB あったので、リポジトリを軽くするために変えた。合わせて約 7MB）。光り方の画像（`_specular`）と、表情用の `_facial.fbx` は入れていない
- MIT の決まり: ライセンスの文（`LICENSE.md`）を素材と一緒に置き、README の「ライセンス」の表に載せた。**売るアプリにも、ゲームの中のクレジット（または同梱の文書）に MIT の表示を入れる必要がある**（UI を作り込むときに、クレジットの画面を作る）
- ほかの服にしたいとき: `Pilot_Female_01`（白いシャツと黒いズボン）は同じ骨組みなので、フォルダを足して `DragPropsBuilder.StarterFolder` と材料の画像の名前を変えれば替えられる

## クレジット

CC-BY と MIT の素材を使うときは、作者の名前（とライセンス）をゲームのクレジットとリポジトリに載せる。例（Sketchfab の説明より）: 「This work is based on "モデルの名前" by 作者 licensed under CC BY 4.0」。
