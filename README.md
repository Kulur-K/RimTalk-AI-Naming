# RimTalk - AI Naming (KLR.RimTalkAINaming)

RimTalk addon for AI-assisted naming. Currently: newborn babies (other naming targets may be added later). The vanilla naming dialog gets a "Consult the AI..." button (babies: first name + nickname, adults: nickname). The birth letter adds "leave it to the AI".

## Spec (keep in sync)
- Birth letter (`ChoiceLetter_BabyBirth.Choices` postfix): adds only "AIにおまかせで名付ける" right after vanilla "Name baby". Consulting is done from the vanilla naming dialog.
- Naming dialog (`Dialog_NamePawn.DoWindowContents` postfix, `NamePawnDialogPatch`): humanlike pawns only (no animals/mechs). Adds a row under Cancel/Accept: "AIと相談..." button + hint, and the chosen candidate's meaning (Tiny, wrapped). The window is grown by the row height (vanilla refits `size` to its own rows each frame; we add our row on top and call `SetInitialSizeAndPosition`). All dialog internals (`pawn`, `names`, `size`, `NameContext.current/editable/nameIndex/maximumNameLength`) are read by reflection; if any is missing the row is not shown. Mode: baby (first name editable and `babyNamingDeadline` not passed) = first + nick; otherwise nickname only (vanilla adults can edit only Nick/Title). No row if nothing we fill is editable.
- Consult window (`Dialog_AINameConsult`): AI suggests N names (setting, default 5) with meaning. Request text; "ask again" avoids names already suggested. "Choose" only fills the naming dialog's editable fields (baby: first+nick; adult: nick) and closes; vanilla Accept decides. Closes itself if the naming dialog closes.
- Adults (nickname mode): prompt asks for new nicknames (first/last kept); context = the person (name, xenotype, backstory, traits, ideo, RimTalk persona), current nickname, age, gender, close people (direct relations), colony name, names used, nickname examples from the game's generator. Meaning = why the nickname suits them. No RimTalk memory is written for adults.
- Babies: the filled candidate is watched; when vanilla Accept names the baby (deadline becomes -1) the parents' memory is written, with the meaning only if the first name is still the AI's.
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
