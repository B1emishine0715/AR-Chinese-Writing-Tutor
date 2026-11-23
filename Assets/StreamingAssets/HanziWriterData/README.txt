Hanzi Writer Data / Make Me a Hanzi / Arphic font data
Copyright (C) 1999 Arphic Technology Co., Ltd.
Licensed under the Arphic Public License; provided without warranty.
See ARPHICPL.TXT for redistribution and modification terms.

Source: https://github.com/chanind/hanzi-writer-data
Pinned revision: 68d10a4b21150cae5e1ebbd223eed289cf32d90c
Original files: data/一.json, data/十.json, data/大.json, data/木.json, data/永.json,
and (added 2026-11-22 for the picture lessons, same pinned revision) data/人.json,
data/山.json, data/日.json, data/月.json, data/水.json, data/火.json, data/林.json,
data/森.json, data/犬.json, data/狗.json, data/猫.json, data/鱼.json, data/鸟.json.
File contents are unmodified; filenames use Unicode code points for portable APK extraction:
U4E00.json = 一, U5341.json = 十, U5927.json = 大, U6728.json = 木, U6C38.json = 永,
U4EBA.json = 人, U5C71.json = 山, U65E5.json = 日, U6708.json = 月, U6C34.json = 水,
U706B.json = 火, U6797.json = 林, U68EE.json = 森, U72AC.json = 犬, U72D7.json = 狗,
U732B.json = 猫, U9C7C.json = 鱼, U9E1F.json = 鸟.

ARCWT modification, 2026-10-15 (extended to the added files on 2026-11-22):
Extract stroke medians, attach stroke names and convert their coordinates to
(x / 1024, (y + 124) / 1024). Preserve all points and their order. The generated
source BuiltInStrokeData.cs.txt is included here so recipients can copy and
modify the derived data under the same Arphic Public License. No extra
restrictions are imposed on these data files.

This license covers the font-derived data, not independent application code.
The application draws constant-width stroke centerlines, not the font outlines.
