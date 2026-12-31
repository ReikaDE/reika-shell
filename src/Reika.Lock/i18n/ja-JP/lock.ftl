# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

lock-screen = 画面ロック中
lock-label = { $host } · セッションはロックされています

## The clock

lock-date = M月d日 dddd
lock-hours-24 = HH
lock-hours-12 = %h
lock-minutes = mm
lock-designator = tt

## The password panel

lock-password = パスワード
lock-unlock = ロック解除
lock-prompt = パスワードを入力してロックを解除
lock-verifying = 確認中…
lock-caps-lock = Caps Lock がオンです
lock-wrong = パスワードが違います。あと { $left } 回で 30 秒待ちになります。
lock-wait = パスワードが違います。{ $seconds } 秒後にもう一度お試しください。
lock-error = 今はパスワードを確認できません。
lock-wrong-faillock = パスワードが違います。あと { $left } 回間違えると、アカウントが { $minutes } 分間ロックされます。
lock-wrong-faillock-forever = パスワードが違います。あと { $left } 回間違えると、管理者が解除するまでアカウントがロックされます。
lock-locked-out = 間違ったパスワードが多すぎるため、アカウントがロックされています。{ $minutes } 分後にもう一度お試しください。
lock-locked-out-forever = 間違ったパスワードが多すぎるため、管理者が解除するまでアカウントがロックされています（faillock --reset）。

## The fingerprint reader

lock-finger-ready = 指紋センサーでも解除できます
lock-finger-again = 指紋を読み取れません。もう一度お試しください。
lock-finger-wrong = 指紋が一致しません。あと { $left } 回試せます。
lock-finger-off = 指紋が一致しません。パスワードをお使いください。
lock-finger-resting = 指紋センサーを使うには、いずれかのキーを押してください
lock-finger-unavailable = 指紋センサーは現在使用できません

## The other screens

lock-hint-title = ロック中
lock-hint = ポインターをここに移すとロックを解除できます

## Now playing

lock-media-previous = 前へ
lock-media-play = 再生
lock-media-pause = 一時停止
lock-media-next = 次へ

## The bottom bar

lock-notifications = 通知 { $count } 件 · ロック中は非表示
lock-battery = { $percent }%
lock-power = 電源
