# UT League
## 概要
ホバーボードでスタジアムを駆け回り、ボールを相手のゴールに入れ合う
1対1のVR対戦ゲーム。Meta Quest 2台を使った通信対戦に対応している。

東京大学のVR開発サークル UT-virtual で制作し、2026年の駒場祭に出展した。
## 使用技術・ツール
-**Engine**:unity

-**Langueage**:C#

-**VersionControll**:Git hub desktop

-**3DModeling** : Blender
 ## 技術的こだわり・工夫
- ホバーボードの移動感覚の調整
等速移動ではスピード感が出ず、一方で急な加減速はVR酔いを招く。この両立のため、移動を一定速度ではなく「スティックを倒し続けるとだんだん加速する」方式に変更し、初速・最大速度・加速度・減速度を独立したパラメータとして調整できるようにして、実機で試行を繰り返しながら値を詰めた。
加えて、酔いの原因となる挙動を個別に抑えた。スティックを離した際に滑りすぎると酔いやすいため減速度を独立して調整できるようにし、急な切り返し時には速度を初速まで落とす処理を入れた。また、壁に衝突して進めない状態では加速を止め、見えている景色と体感のズレが生じないようにしている。
- 通信対戦環境の構築
2台のVR端末での二人対戦を実現するため、Netcode for GameObjects を用いた通信対戦環境を構築した。VRでは自分の動きに遅延が生じると酔いに直結するため、自分が操作するプレイヤーはローカルで動かし、ネットワーク上では相手に見せるためのアバターのみを同期する構成とした。
また、プレイヤーが CharacterController であるためボールを物理的に押しせないという問題に対し、ホスト側でアバターの当たり判定とボールの重なりを判定し、プレイヤーの移動速度に応じてボールを弾く処理を自作した。ボールの物理計算はホストに一元化して位置を全端末へ同期することで、両プレイヤーに同じ挙動が見えるようにしている。
## 遊び方

Meta Quest 2台を使った1対1の対戦ゲームです。
ホバーボードで空中を移動し、フィールド中央のボールを相手のゴールに入れます。

### ルール
- 試合時間は180秒
- BLUE(ホスト)とRED(参加側)に分かれて対戦
- 時間切れで同点の場合は60秒の延長戦。延長中は先に1点取ったほうの勝ち
- 延長でも決まらなければ引き分け

### 操作方法
| 操作 | ボタン |
|---|---|
| 移動 | 左スティック |
| 視点操作 | 右スティックを回転 |
| ダッシュ | 左スティック押し込み |
| ブースト | 右トリガー |
| ジャンプ | Bボタン |
| 部屋を作る(ホスト) | X |
| 参加する | Y |

### 動作環境
- Meta Quest 2台(モバイルWi-Fiルーターで同一ネットワークに接続)
- Unity 6000.0.58f / Netcode for GameObjects 2.x

## プレイ画面
スタート画面

<img width="344" height="224" alt="スクリーンショット 2026-12-03 152414" src="https://github.com/user-attachments/assets/d1db1ec6-1f54-4352-8d00-944c91df5da6" />

マッチング画面

<img width="640" height="400" alt="スクリーンショット 2026-12-03 152421" src="https://github.com/user-attachments/assets/87387f23-26af-4066-81aa-3ea5fca16682" />

試合の画面

<img width="640" height="400" alt="スクリーンショット 2026-12-03 152611" src="https://github.com/user-attachments/assets/e938027f-cf32-449d-863a-fdf9e1319b85" />

<img width="640" height="400" alt="スクリーンショット 2026-12-03 152523" src="https://github.com/user-attachments/assets/046a6149-c58a-4f5e-bf4b-10caa59a0a4c" />

遊んでくれた方に向けての画面

<img width="530" height="281" alt="スクリーンショット 2026-12-03 152653" src="https://github.com/user-attachments/assets/2916c62a-413f-4c22-a4b9-2f1400bb7f1b" />


## 駒場祭で実際に遊んでくれた方々の写真
<img width="2880" height="2160" alt="image" src="https://github.com/user-attachments/assets/4212a171-8261-40ae-b9bd-f3443ba47eb4" />
<img width="2880" height="2160" alt="image" src="https://github.com/user-attachments/assets/864796dc-ea66-4a19-bc71-048fdb3474f4" />
<img width="2880" height="2160" alt="image" src="https://github.com/user-attachments/assets/8d85703e-73e0-4141-8f39-73e4cf933640" />


