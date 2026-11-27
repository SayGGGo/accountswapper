#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "$(readlink -f -- "$0")")"

if [[ "$(uname -m)" != x86_64 ]]; then
  echo "Ошибка: эта сборка поддерживает только Linux x86_64 (64-битные Intel и AMD)." >&2
  exit 1
fi
if [[ ! -f ./AccountSwapper ]]; then
  echo "Ошибка: рядом с install.sh не найден файл AccountSwapper." >&2
  exit 1
fi
if [[ $(id -u) -eq 0 ]]; then
  echo "Запустите установщик от обычного пользователя: права администратора будут запрошены только для установки пакетов." >&2
  exit 1
fi
if ! command -v sudo >/dev/null 2>&1; then
  echo "Для установки зависимостей нужен sudo. Установите его и повторите запуск." >&2
  exit 1
fi

echo "Установка системных зависимостей Account Swapper…"
if command -v apt-get >/dev/null 2>&1; then
  sudo apt-get update
  sudo apt-get install -y libwebkit2gtk-4.1-0 nodejs npm xdg-utils
elif command -v dnf >/dev/null 2>&1; then
  sudo dnf install -y gtk3 webkit2gtk4.1 nodejs npm xdg-utils
elif command -v pacman >/dev/null 2>&1; then
  sudo pacman -S --needed --noconfirm gtk3 webkit2gtk-4.1 nodejs npm xdg-utils
elif command -v zypper >/dev/null 2>&1; then
  sudo zypper --non-interactive install gtk3 libwebkit2gtk-4_1-0 nodejs npm xdg-utils
else
  echo "Пакетный менеджер не поддерживается. Установите GTK 3, WebKitGTK 4.1, Node.js, npm и xdg-utils, затем запустите ./AccountSwapper." >&2
  exit 1
fi
chmod u+x ./AccountSwapper
echo "Зависимости установлены. Запускаем Account Swapper…"
exec ./AccountSwapper
