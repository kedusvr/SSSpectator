# SSSpectator

ScoreSaberでライブ公開中のプレイヤーを、Beat Saber内(VR)でBeatLeaderのリプレイ機能を使って観戦するmodです。

*Watch ScoreSaber live players in VR using the BeatLeader replayer (Beat Saber 1.40.8, PC). UI is mostly English; this README is in Japanese.*

> **非公式のmodです。** ScoreSaber、BeatLeader、Beat Gamesとは関係ありません。
> ScoreSaberの公開されていない通信仕様と、BeatLeaderやScoreSaber modの内部機能を使っているため、更新で予告なく動かなくなることがあります。自己責任で使ってください。

## 機能
- オンラインのプレイヤー一覧(PPv3の順位・pp・国旗・プレイ中の表示、世界/国別)
- 数秒遅れのライブ観戦。相手が曲を変えると自動で切り替え
- 持っていない譜面をBeatSaverから自動取得
- 観戦チャットの表示と書き込み(日本語のかな入力・漢字変換つき)

## 必要なもの
- Beat Saber 1.40.8 (PC)
- BSIPA、BeatLeader、BeatSaberMarkupLanguage (BSML)、SongCore
- チャットに書き込む場合のみ: ScoreSaber mod(ログイン済み)

## 入れ方
1. このページ右側の **Releases** から `SSSpectator.dll` をダウンロードする
2. Beat Saberを終了し、`SSSpectator.dll` をBeat Saberのフォルダの `Plugins` に入れる
3. Beat Saberを起動する

更新するときは、同じ場所のdllを上書きしてください。削除するときはdllを消します。

## あると便利なプラグイン: ReplayRepeat
**ReplayRepeat** も一緒に入れると、リプレイ中の数秒の巻き戻し・早送りや、再生速度の変更ができるようになり、相手との時間のずれなどを調整できます。必須ではありません。

ライブ観戦では、まだ受信していない先までは進めません。追いつくと一時停止して、たまったら再開します。

## 使い方
1. ソロの曲選択画面で、左のパネルの MODS から **SS Spectate** を開く
2. **Refresh** を押し、観戦したい人の名前を押す
3. 相手がプレイ中なら再生が始まる

| ボタン | 内容 |
|---|---|
| World / Country | 全員と国別の切り替え。国は `<` `>` で選ぶ |
| Delay | 遅れを 0/1/3/5/8/12秒から選ぶ(最初は5秒。次の曲から反映) |
| Chat | チャット欄の表示/非表示 |
| Stop | 観戦をやめる |

自分で曲を遊ぶ前は **Stop** を押してください(押さないと、遊び終わったあとに再生が始まります)。

## 観戦チャット
相手を選んでいる間は、曲選択中・曲の合間・リプレイ中に表示されます。下のハンドルをつかむと動かせ、スティックで前後します。

- **入力**: キーボードを開く。ローマ字はひらがなになる。**かな/ABC** で切り替え
- **変換**: 漢字にする。**削除** でひらがなに戻る
- **GG** / **Nice!**: 押すとすぐ送られる
- 書き込みは、ScoreSaber modの接続を使って **あなたのScoreSaberの名前で** 送ります。送る前に相手の部屋に観戦者として入ります
- サーバーに拒否されて送れない場合があります

## 通信先
| 通信先 | 用途 |
|---|---|
| ScoreSaber | 一覧、プレイの受信、プロフィール、チャット |
| BeatSaver | 譜面のダウンロード |
| flagcdn.com | 国旗の画像 |
| Google (transliterate) | **変換** を押したときだけ、打ったひらがなを送信 |

このmod自身はログイン情報を読み取らず、保存もしません。

## 制限
- 受信が追いつかないと(相手のポーズや回線の詰まり)、再生が一時停止します
- 曲の受信中は、リプレイUIのシークバーの長さが正しくないことがあります
- 壁の接触は再現しないため、その場合はスコアやコンボがずれます
- 10秒未満で終わったプレイは飛ばします
- BeatSaverにない版の譜面やOST曲は観られません
- ライブ公開をオフにしている人は一覧に出ません

## 不具合の報告
`Logs\_latest.log` の `SSSpectator` を含む行と、その下の数行を添えてください。
