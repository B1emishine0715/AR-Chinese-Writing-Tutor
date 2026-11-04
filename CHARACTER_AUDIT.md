# Character audit — 2026-10-15

The library contains five characters. The main scene starts with 永, although
the character selector order is 一, 十, 大, 木, 永.

| Character | Pinyin | Strokes | Verified teaching sequence |
| --- | --- | --- | --- |
| 一 | yī | 1 | 横 |
| 十 | shí | 2 | 横、竖 |
| 大 | dà | 3 | 横、撇、捺 |
| 木 | mù | 4 | 横、竖、撇、捺 |
| 永 | yǒng | 5 | 点、横折钩、横撇、撇、捺 |

## Findings and changes

The previous 永 had five arrays but the wrong five strokes: its second stroke
was only the beginning of a horizontal fold, its third duplicated the central
vertical as a separate hook, the independent left 横撇 was absent, and the fourth
stroke was on the left instead of falling from the upper right towards the centre.
The previous tests checked stroke count and progression, so they did not detect
the wrong shape.

The other four characters had the expected stroke count and ordering. All five
now use ordered median paths from [Hanzi Writer Data](https://github.com/chanind/hanzi-writer-data),
revision `68d10a4b21150cae5e1ebbd223eed289cf32d90c`, derived from Make Me a Hanzi
and Arphic font data. Their original coordinates and proportions are preserved
by a single affine transform into the square character box. These are practice
centerlines, not a simulation of calligraphic thickness or pressure.

The guide renderer now interpolates along those same paths rather than applying
Catmull–Rom smoothing, which could overshoot folds/hooks and make the visible
guide differ from the path used for grading.

References used to cross-check stroke structure:
- [永 stroke sequence](https://www.zuowenxue.com/zidian/bishun/6C38/)
- Han Dian: [一](https://zdic.net/hans/%E4%B8%80), [十](https://zdic.net/hans/%E5%8D%81),
  [大](https://zdic.net/hans/%E5%A4%A7), [木](https://zdic.net/hans/%E6%9C%A8)
- The five original stroke outline/median files bundled under
  `Assets/StreamingAssets/HanziWriterData`, together with the unchanged license
  and derived data source. Regenerate using `python3 Tools/import_character_medians.py`.

## Verification

- M4 play-mode suite: **219 passed, 0 failed**, report `Logs/M4-character-audit.txt`.
- Checks cover all 15 strokes: names/order, in-bounds coordinates, unchanged
  guide geometry, accepting the displayed path, rejecting its reverse, and
  completing TRACE/WRITE for every character.
- Explicit 永 structure checks cover the combined second stroke, left third
  stroke and upper-right fourth stroke.
- Visual review: `Logs/character-audit.png` shows all five corrected paths and
  the old/new 永 comparison.

Build target: **AR Chinese Input Test 0.7**, package
`com.gatech.archinesewritingtutor.inputtest`, APK `Builds/Quest/ARCWT-InputTest-v6.apk`.
Android build report: `Logs/character-audit-build.txt`.

The final Android build succeeded with 0 errors (6 build warnings). The APK's
bundled source data, derived data and license were compared byte-for-byte with
the local files. Installed and launched on Quest 3; Android package inspection
confirms version 0.7. Startup log: `Logs/quest-v7-launch.log`.
