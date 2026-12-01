# RimTalk - AI Naming (KLR.RimTalkAINaming)

RimTalk addon for AI-assisted naming. Currently: newborn babies (other naming targets may be added later). When a baby is born, the birth letter offers: name it yourself (vanilla), consult the AI, or leave it to the AI.

## Spec (keep in sync)
- Birth letter (`ChoiceLetter_BabyBirth.Choices` postfix): adds "AIと相談して名付ける" and "AIにおまかせで名付ける" right after vanilla "Name baby".
- Consult window (`Dialog_AINameConsult`): AI suggests N names (setting, default 5) with first, nick and meaning. Per-baby request text; "ask again" avoids names already suggested. Choose = apply directly. "Edit before choosing" = vanilla Dialog_NamePawn prefilled; memory is written when vanilla accepts (deadline becomes -1).
- Delegate: one name, applied automatically, letter with the meaning. Setting "always delegate": runs at `ChoiceLetter_BabyBirth.Start`, birth letter does not auto-open.
- Family name is kept. Only first and nick are chosen. NameSingle pawns get a single name.
- AI call: `RimTalk.Service.AIService.Query<BabyNameData>(TalkRequest)`, uses RimTalk's provider. Language = `RimTalk.Data.Constant.Lang`.
- Context: baby gender/xenotype/family name, parents (name, xenotype, backstory, traits, ideo, RimTalk persona), siblings, colony name, main ideo (culture, memes), biome, season, weather, year, names already used.
- RimTalk memory: parents get milestone `KLR_NamedChild` (weight 80) with name and meaning. Memories targeting the baby have the placeholder name replaced. No Harmony patches on RimTalk, only its public members, to stay compatible with other RimTalk addons.
- Display: the consult title, the parents line and the "AI is thinking" message use full names (the newborn's placeholder short name is the family name, which reads like the mother).
- Japanese game language: the meaning's full-width punctuation is converted to the game's style (、→", " 。→". " ？→"?" ！→"!"). Names are not converted.
- Memory rename: if the placeholder short name is also another pawn's name (e.g. the mother's), only the memory's target name is updated, not the note text.
- Default naming style: names that fit RimWorld's world (far-future frontier planet, many cultures) and the feel of the game's name lists; may lean toward the parents' culture/ideo/xenotype. Names are written in `Constant.Lang`, in the same script and style as the example names (language-independent; e.g. katakana in Japanese because the game's Japanese name lists are katakana). Names native to that language only when the naming style / per-baby request / parents' culture clearly asks. The naming style setting and the per-baby request take priority.
- Style examples: 10 names from `PawnBioAndNameGenerator.GeneratePawnName(baby, NameStyle.Full, ..., xenotype)` (first names, deduplicated, inside `Rand.PushState/PopState`, errors ignored) are added to the context as "for style only, do not copy".
- Only one auto request at a time. Nothing is saved; unfinished requests are dropped on load.

## Build
`powershell -ExecutionPolicy Bypass -File build.ps1` (RimWorld must be closed for deploy). RimTalk.dll / 0Harmony.dll are found in `refs\` or the Workshop folder (the installed version's folder first, else the newest version folder; archived copies under `LastVersion\` are skipped).
