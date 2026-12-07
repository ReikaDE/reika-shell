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
