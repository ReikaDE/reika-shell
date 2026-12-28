# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Bluetooth アプレット。

bluetooth = Bluetooth
bluetooth-settings = Bluetooth の設定

bluetooth-on = オン
bluetooth-off = オフ
bluetooth-turning = 切り替え中…
bluetooth-visible = 公開
bluetooth-visible-as = { $name } として表示
bluetooth-hidden = 非公開

bluetooth-is-off = Bluetooth はオフです
bluetooth-off-note = オンに戻すと、ペアリング済みのデバイスに再接続します。
bluetooth-switched-off = Bluetooth は本体のスイッチでオフになっています
bluetooth-turn-on = オンにする
bluetooth-turn-failed = Bluetooth をオンにできませんでした。もう一度お試しください。

bluetooth-connected = 接続済み
bluetooth-paired = ペアリング済み
bluetooth-nearby = 近くのデバイス
bluetooth-searching = 検索中…
bluetooth-search-again = もう一度検索
bluetooth-nothing = デバイスが見つかりません。デバイスをペアリングモードにして、もう一度検索してください。
bluetooth-unnamed = 名前のないデバイス { $count } 台は表示していません。

bluetooth-not-connected = 未接続
bluetooth-connecting = 接続中…
bluetooth-disconnecting = 切断中…
bluetooth-pairing = ペアリング中…
bluetooth-pair-failed = ペアリングできませんでした
bluetooth-connect-failed = 接続できませんでした
bluetooth-battery = { $value }%
bluetooth-battery-low = { $value }% · 残りわずか

bluetooth-kind-mouse = マウス
bluetooth-kind-keyboard = キーボード
bluetooth-kind-headphones = ヘッドホン
bluetooth-kind-speaker = スピーカー
bluetooth-kind-phone = スマートフォン
bluetooth-kind-computer = コンピューター
bluetooth-kind-gamepad = ゲームコントローラー
bluetooth-kind-tablet = ペンタブレット
bluetooth-kind-other = その他のデバイス

bluetooth-row = { $name }、{ $state }
bluetooth-row-battery = { $name }、{ $state }、バッテリー { $value }%

bluetooth-pair = ペアリング
bluetooth-connect = 接続
bluetooth-disconnect = 切断
bluetooth-forget = 登録を解除
bluetooth-cancel = キャンセル
bluetooth-try-again = 再試行
bluetooth-close = 閉じる

bluetooth-compare = { $name } に同じコードが表示されていることを確認してください。
bluetooth-asked-compare = { $name } がペアリングを求めています。同じコードが表示されていることを確認してください。
bluetooth-codes-match = 一致したのでペアリング
bluetooth-asked = { $name } がこのコンピューターとのペアリングを求めています。
bluetooth-allow = 許可
bluetooth-refuse = 許可しない
bluetooth-type = { $name } でこのコードを入力し、Enter を押してください。
bluetooth-waiting-keyboard = キーボードの入力を待っています…
bluetooth-waiting-device = デバイスを待っています…
bluetooth-code = コード { $code }

bluetooth-pair-try-again = { $name } とペアリングできませんでした。ペアリングモードで近くにあることを確認して、もう一度お試しください。
bluetooth-pair-refused = { $name } がペアリングを受け付けなかったか、コードが違います。
bluetooth-pair-pin = { $name } はこのコンピューターでの PIN 入力が必要ですが、まだ対応していません。
bluetooth-connect-try-again = { $name } に接続できませんでした。電源が入っていて近くにあることを確認して、もう一度お試しください。
bluetooth-connect-forgotten = { $name } 側でこのコンピューターの登録が消えています。ここで登録を解除してから、もう一度ペアリングしてください。
bluetooth-connect-nothing = { $name } には、このコンピューターから接続できる機能がありません。

bluetooth-tip = { $count ->
        [0] Bluetooth: 接続中のデバイスなし
       *[other] Bluetooth: { $count } 台のデバイスに接続中
    }
bluetooth-tip-off = Bluetooth オフ
bluetooth-tip-asks = Bluetooth: ペアリングを待っているデバイスがあります
