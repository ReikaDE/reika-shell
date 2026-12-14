# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

## The launcher button

shell-launcher = アプリケーション

## The clock

shell-clock-date = M月d日(ddd)
shell-clock-time-24 = HH:mm
shell-clock-time-12 = tt h:mm
shell-clock-full-date = yyyy年M月d日 dddd

## The task manager

shell-group-title = { $app } · { $count } 個のウィンドウ

## A task button's menu

shell-task-minimize = 最小化
shell-task-restore = 元に戻す
shell-task-maximize = 最大化
shell-task-unmaximize = 元のサイズに戻す
shell-task-move-to = デスクトップへ移動
shell-task-desktop = { $number }  { $name }
shell-task-desktop-number = デスクトップ { $number }
shell-task-close = 閉じる
shell-task-close-all = すべて閉じる

## The pager

shell-pager-desktop = デスクトップ { $number } · { $name }(ウィンドウ { $count } 個)
shell-pager-desktop-number = デスクトップ { $number }(ウィンドウ { $count } 個)

## The menus

shell-panel-settings = パネルの設定…
shell-desktop-wallpaper = 壁紙とテーマ…
shell-desktop-displays = ディスプレイの設定…

## The tray

shell-tray-expander = 隠れたアイコンを表示
shell-tray-overflow = ステータスと通知
shell-tray-settings = トレイの設定
shell-tray-pin = 開いたままにする
shell-tray-nothing-hidden = 隠れているものはありません。
shell-tray-no-items = ステータスアイコンを表示しているプログラムはありません。
shell-tray-auto = 必要なときに表示
shell-tray-shown = 常に表示
shell-tray-hidden = 常に隠す
shell-tray-disabled = 無効
shell-tray-not-responding = { $name } は応答していません
shell-tray-loading = 読み込み中…
shell-tray-menu-not-responding = プログラムが応答していません。
shell-tray-menu-broken = このメニューは表示できません。
shell-tray-menu-empty = 項目なし

## The calendar

shell-calendar = カレンダー
shell-calendar-date = yyyy年M月d日
shell-calendar-previous = 前の月
shell-calendar-next = 次の月
shell-calendar-world-clocks = 世界時計
shell-calendar-days = { $days ->
        [1] +1 日
        [-1] −1 日
       *[other] { $days } 日
    }

## The launcher

shell-launcher-name = アプリケーションランチャー
shell-launcher-browse = 表示
shell-launcher-favorites = お気に入り
shell-launcher-all = すべてのアプリ
shell-launcher-network = ネットワーク
shell-launcher-media = メディア
shell-launcher-development = 開発
shell-launcher-system = システム
shell-launcher-search = アプリを検索
shell-launcher-key = Meta
shell-launcher-results = 検索結果
shell-launcher-no-matches = 「{ $query }」に一致するものはありません
shell-launcher-no-favorites = お気に入りはまだありません。プログラムを右クリックして追加します。
shell-launcher-nothing = ここにはプログラムがありません。
shell-launcher-morning = おはようございます、{ $name }さん
shell-launcher-afternoon = こんにちは、{ $name }さん
shell-launcher-evening = こんばんは、{ $name }さん
shell-launcher-lock = ロック
shell-launcher-logout = ログアウト
shell-launcher-shutdown = シャットダウン
shell-launcher-add-favorite = お気に入りに追加
shell-launcher-remove-favorite = お気に入りから削除

## 通知

shell-notifications = 通知
shell-notifications-count = { $count ->
        [0] 新しい通知はありません
       *[other] 通知 { $count } 件
    }
shell-notifications-empty = 新しい通知はありません
shell-notifications-clear-all = すべて消去
shell-notifications-dnd = 応答不可
shell-notifications-dismiss = 閉じる
shell-notifications-now = たった今

## OSD

shell-osd-volume = 音量
shell-osd-microphone = マイク
shell-osd-brightness = 明るさ
shell-osd-mute = ミュート
shell-osd-level = { $what } { $value }%
shell-osd-muted = { $what } はミュート中
shell-osd-dnd-on = 応答不可: オン
shell-osd-dnd-off = 応答不可: オフ

## 音量アプレット

shell-audio = オーディオ
shell-audio-output = 出力
shell-audio-microphone = マイク
shell-audio-programs = アプリケーション
shell-audio-muted = ミュート中
shell-audio-mute = { $what } をミュート
shell-audio-unmute = { $what } のミュートを解除
shell-audio-no-server = オーディオサーバーがありません
shell-audio-no-programs = 再生中のものはありません
shell-audio-tip = 音量 { $value }%
shell-audio-tip-muted = 音量: ミュート中
shell-audio-settings = サウンドの設定…

## 電源アプレット

shell-power = 電源とバッテリー
shell-power-charging = 充電中
shell-power-discharging = バッテリー駆動
shell-power-full = 充電完了
shell-power-waiting = 接続済み、充電していません
shell-power-empty = 空
shell-power-full-in = 満充電まで { $time }
shell-power-left = 残り { $time }
shell-power-hours = { $hours } 時間 { $minutes } 分
shell-power-minutes = { $minutes } 分
shell-power-profile = 電源プロファイル
shell-power-saver = 省電力
shell-power-balanced = バランス
shell-power-performance = パフォーマンス
shell-power-performance-note = 消費電力が増え、発熱も多くなります。
shell-power-screen = 画面の明るさ
shell-power-keyboard = キーボードのバックライト
shell-power-block-sleep = スリープと画面ロックを止める
shell-power-devices = デバイス
shell-power-low = { $value }% · 残りわずか
shell-power-tip = バッテリー { $value }%、{ $state }
shell-power-settings = 電源の設定…
