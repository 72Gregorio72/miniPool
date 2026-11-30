# MiniPool — Specifica SFX e musica (rifacimento)

Autore: sound designer (con ruolo di audio direction, team individuale). Nessuna sound bible: la direzione sotto deriva dal brief e va considerata la bozza di palette.

## 1. Direzione sonora (palette)

- **Principio**: due famiglie nette.
  - **Fisiche (palla, sponda, stecca, buca, atterraggio, moduli)**: materiali reali, asciutti, vicini al microfono, nessun elemento synth. Il "low poly" lo dà la pulizia e la brevità, non l'effetto.
  - **Feedback (Click, Win, Fail, Crown, e in parte Boost/Portal)**: stilizzati, strumenti veri (marimba, glockenspiel, pizzicato), brevi, in tonalità con la musica (Do maggiore / La minore).
- **Perché ora suona male** (cause e rimedi applicati ai prompt):
  1. Le parole "arcade / stylized / satisfying" nei suoni fisici aggiungono zap e synth: tolte dai prompt fisici.
  2. Il suffisso lungo con molti "no ..." confonde il modello (le negazioni spesso lo portano a generare proprio quelle cose, e "silence before and after" lascia silenzio): sostituito da una sola frase positiva finale, diversa per famiglia ("close-miked, dry, studio-recorded single hit").
  3. Materiali generici ("rubbery thump") danno suoni molli: ora si nominano materiali veri (palla in resina fenolica, gomma K-66, ardesia sotto panno di lana, stecca in acero con punta di cuoio).
  4. Durata richiesta: l'API accetta minimo 0.5 s. Per i colpi brevi si chiede 0.5 s e il generatore taglia a `max`. Il file non deve contenere altro che il colpo.
- **Nessun suffisso aggiunto dal generatore**: i prompt sotto sono completi. `Tools/make_sfx.mjs` va aggiornato per non appendere più il suffisso comune (azione per chi implementa).
- **Generazione**: 3 chiamate separate per kind (non un solo prompt per 3 file) e scelta a orecchio dei migliori; scartare ogni risultato con coda/riverbero visibile. Con prompt_influence alto le varianti si somigliano: per variare, aggiungere un dettaglio diverso per variante (vedi colonna prompt: "A/B/C").

## 2. Tabella SFX

Colonne: kind | tenere/rifare | prompt completo | durata chiesta (s) | max tenuto (s) | prompt_influence | pitch random ± % | volume relativo 0..1

### 2.1 Fisici (famiglia "materiale reale")

| Kind | Tenere/Rifare | Prompt completo | Chiesta | Max | Infl. | Pitch | Vol |
|---|---|---|---|---|---|---|---|
| Ball | Rifare: mp3 di origine ignota, passata precedente; serve il "tac" cristallino della resina | A: "Single sharp click of two phenolic resin billiard balls colliding, bright crisp 'tock', hard glassy attack, very short decay, close-miked, dry, studio-recorded single hit" / B: stessa frase ma "slightly lower pitched, heavier click" / C: "slightly higher pitched, lighter click" | 0.5 | 0.15 | 0.8 | 4 | 0.85 |
| BallSoft | Rifare: deve essere un "tic" leggero, non un Ball abbassato | "Tiny soft tick of two billiard balls barely touching, light ceramic 'tik', quiet, almost no body, very short, close-miked, dry, studio-recorded single hit" | 0.5 | 0.12 | 0.8 | 4 | 0.5 |
| Cushion | Rifare: l'utente non lo gradisce; "rubbery thump" suona molle. Meglio il "thud" corto della gomma K-66 con un attacco secco della palla | A: "Short dull thud of a billiard ball hitting the firm rubber cushion of a pool table rail, tight low 'thup' with a tiny hard click at the start, no ring, no wood knock, close-miked, dry, studio-recorded single hit" / B: "... slightly deeper, more muted" / C: "... slightly sharper attack" | 0.5 | 0.2 | 0.85 | 4 | 0.75 |
| CushionSoft | Rifare: stesso motivo; qui un fruscio-tocco leggero, timbro diverso | "Very light muted pat of a slow billiard ball rolling into the rubber cushion of a pool table, soft 'pff' with no click, quiet, very short, close-miked, dry, studio-recorded single hit" | 0.5 | 0.18 | 0.8 | 4 | 0.45 |
| Cue | Rifare: mp3 di origine ignota; serve il colpo di cuoio su resina | A: "Sharp 'tick-tock' of a leather cue tip striking a billiard cue ball, crisp wooden-ceramic snap, tight and punchy, very short, close-miked, dry, studio-recorded single hit" / B: "... slightly deeper" / C: "... slightly brighter" | 0.5 | 0.15 | 0.8 | 3 | 0.8 |
| CueSoft | Rifare: tocco di stecca delicato (tiri deboli) | "Gentle soft tap of a leather cue tip nudging a billiard ball, small muted 'tp', quiet, very short, close-miked, dry, studio-recorded single hit" | 0.5 | 0.12 | 0.8 | 3 | 0.5 |
| Pocket | Rifare (tenere solo se l'orecchio lo giudica ok: valutare dopo A/B): serve "tonf" della palla + rotolio breve nella rete, non lungo | A: "Billiard ball dropping into a pool table pocket, quick leather-net 'thup' then a short low rumble of rolling inside, ends cleanly, close-miked, dry, studio-recorded single hit" / B e C: variare "slightly deeper" / "slightly shorter" | 1.0 | 0.5 | 0.75 | 3 | 0.8 |
| Land | Tenere il concetto, rifare il prompt: "dull thud" generico | "Soft heavy thump of a billiard ball landing on felt-covered slate, dull low 'dup' with a tiny click, no bounce, no ring, close-miked, dry, studio-recorded single hit" | 0.5 | 0.25 | 0.8 | 4 | 0.65 |

### 2.2 Moduli (fisici con carattere di gioco)

| Kind | Tenere/Rifare | Prompt completo | Chiesta | Max | Infl. | Pitch | Vol |
|---|---|---|---|---|---|---|---|
| Boost | Tenere con ritocco: whoosh+zip è leggibile; accorciare e togliere l'indeterminato "bright rising zip" | "Short fast whoosh with a quick rising air swish, like a ball shot forward along a track, punchy start, clean cutoff, dry, studio-recorded single sound" | 0.5 | 0.45 | 0.7 | 5 | 0.6 |
| Fan | Rifare: l'utente non lo gradisce; "whoosh/fwoosh" è rumore bianco. Meglio un soffio rotante + "pop" di lancio verso l'alto (due parti: raffica corta + piccolo rimbalzo d'aria) | A: "Quick upward burst of air from a small fan, a short 'fwuh' puff that rises in pitch, with a tiny soft pop at the start, like a ping pong ball blown upward, clean cutoff, dry, studio-recorded single sound" / B: "... slightly lower and heavier" / C: "... slightly lighter and quicker" | 0.5 | 0.4 | 0.7 | 5 | 0.6 |
| Portal | Rifare: "sci-fi zap" sporca; meglio due note di glockenspiel con glissando | "Short magical 'bloop-ding' with a quick upward pitch slide then a bright glockenspiel note, playful teleport sound, clean and tonal, dry, studio-recorded single sound" | 0.5 | 0.5 | 0.7 | 0 | 0.6 |
| Bumper | Tenere con ritocco: "pop metallico" ok, evitare il "molla" lungo | "Pinball bumper hit, a short bright metallic 'bonk' with a tiny spring boing, tight and punchy, dry, studio-recorded single sound" | 0.5 | 0.35 | 0.75 | 5 | 0.7 |
| Manhole | Tenere: clank corto, nessun commento | "Small metal ball dropping into a steel cup, single short hollow 'tink-clunk', no ring-out, close-miked, dry, studio-recorded single hit" | 0.5 | 0.4 | 0.75 | 4 | 0.65 |
| Spikes | Rifare: "crunch" tende a rumore; serve un colpo netto e leggibile come "morte" ma non macabro (gioco rilassato) | "Short sharp metallic 'shing-crack' of a ball hitting metal spikes then a quick cartoonish crunch, punchy, clean cutoff, dry, studio-recorded single sound" | 0.5 | 0.4 | 0.75 | 3 | 0.7 |
| Magnet | Tenere con ritocco | "Steel ball snapping onto a strong magnet, single short 'clack' with a slight metallic hum rise just before, tight, close-miked, dry, studio-recorded single hit" | 0.5 | 0.35 | 0.75 | 4 | 0.6 |
| Button | Tenere: breve; verificare solo che non abbia coda | "Single click of a pressed plastic arcade button, short hard 'tk-clk', close-miked, dry, studio-recorded single hit" | 0.5 | 0.15 | 0.8 | 3 | 0.6 |
| Gate | Rifare: "stone gate" produce rumble lungo e sporco; tagliato a 0.55 s suona mozzo. Meglio "thunk" meccanico corto, niente trascinamento | "Short heavy mechanical 'chunk-thud' of a small block sliding into place, solid low thunk with a quick grind at the start, clean cutoff, close-miked, dry, studio-recorded single sound" | 0.5 | 0.4 | 0.75 | 4 | 0.65 |

### 2.2b Moduli nuovi (2026-11-30)

Stessa famiglia dei moduli: materiali veri nominati, colpo asciutto, morti leggibili ma mai macabre. Prompt completi (3 varianti A/B/C) in `Tools/make_sfx.mjs`. Volume = misura RMS attiva dopo il taglio (picco sempre -0.9 dBFS), confrontata coi moduli esistenti (Spikes -17..-20, Fan/Boost/Manhole -9..-18 dB).

| Kind | Quando | Chiesta | Max | Infl. | Pitch | Vol | Note QC |
|---|---|---|---|---|---|---|---|
| Saw | sega `@` uccide la palla (`Kill`) | 0.5 | 0.45 | 0.75 | 4 | 0.7 | 0.19 / 0.36 / 0.40 s, -15..-18 dB |
| WormIn | il verme ingoia la palla | 0.7 | 0.55 | 0.7 | 4 | 0.65 | 3 × 0.55 s, -14..-16 dB |
| WormOut | la palla risputata nella sabbia dell'altro verme | 0.5 | 0.35 | 0.75 | 4 | 0.55 | v3 rifatta (era -26 dB, 10 dB sotto le altre) |
| PenguinTake | il pinguino prende la palla (prima: Bumper) | 0.5 | 0.45 | 0.7 | 3 | 0.6 | 0.45 / 0.27 / 0.25 s |
| PenguinPut | il pinguino posa la palla sulla neve (prima: Land) | 0.5 | 0.3 | 0.8 | 4 | 0.5 | 0.22..0.3 s |
| Splash | palla che entra in acqua (prima: Land) | 0.5 | 0.45 | 0.75 | 5 | 0.65 | v1 rifatta (era -25 dB), ora 0.07 s "plunk" |
| Lava | palla vaporizzata dalla lava (prima: Spikes) | 0.7 | 0.6 | 0.7 | 4 | 0.85 | tutte -21.5 dB: guadagno alzato a 0.85 |
| SpikesTimed | punte a tempo `!`/`&` che salgono/scendono (prima: Gate); la morte resta Spikes | 0.5 | 0.25 | 0.8 | 4 | 0.4 | si ripete ogni periodo: volume basso |
| Vortex | palla che entra in un vortice da fuori | 0.5 | 0.5 | 0.7 | 4 | 0.5 | v3 rifatta due volte (-22.8 → -17 dB) |
| Wind | palla che entra nel vento di un ventilatore `U` da fuori | 0.5 | 0.45 | 0.7 | 5 | 0.5 | 3 × 0.45 s, -16..-18 dB |

Tutti: attacco a 0 ms, ultimo campione 0 (dissolvenza), nessuna clip scartata da `Sfx.Clean` (durate ≤ Max).

### 2.2c Suoni continui (loop, `Sfx.Loop`)

`node Tools/make_sfx.mjs --loop [Nome]`: loop da 4 s (`loop: true`, stereo), take in `production/audio/sfx-e-musica/loops/`, la scelta normalizzata a -20 dB RMS (picco max -0.4) in `Assets/Resources/Audio/Loop/<Nome>.wav`. Mai tagliati da `Sfx.Clean`. In gioco `Sfx.Loops` (dopo ogni `PoolPhysics.Simulate`, mai in `Predict`) somma per palla: nastro che la porta davvero 0.6, piattaforma sotto 0.6, ghiaccio 0.2 + v/8, sabbia (anche verme) 0.2 + v/4; volume max 1 × `LoopGain` (0.35 / 0.3 / 0.35 / 0.25), sfumato in 0.25 s, pitch 0.9–1.1 col livello.

| Loop | Take scelto | Perché |
|---|---|---|
| Belt | Belt1 | giunzione 0.8× il passo medio, livello costante (CV 0.02) |
| Ice | Ice1 (2° giro) | il 1° prompt ("icy ring") dava ghiaccio che scricchiola (picchi a 0 dBFS, ±25 dB ogni 100 ms): rifatto con "even, smooth, airy sliding hiss" |
| Sand | Sand1 | più regolare di Sand2 (CV 0.21 contro 0.34), giunzione 0.5×; cresta alta, resta a -25 dB RMS |
| Platform | Platform2 | giunzione 1.3×, inizio/fine a 0.6 dB |

## 3b. Musica per mondo (2026-11-30)

`Sfx.PlayMusic(world)`: crossfade di 1.2 s tra due AudioSource. Regola: livelli, editor e online = il mondo dei colori del tavolo (`GameManager.ApplyWorld`, online la skin del tavolo dell'host); menu (home, mappa, skin, impostazioni, multiplayer) = `MusicMenu`; selezione livelli di un mondo = la musica di quel mondo (la sua stanza). File: `MusicMenu.wav`, `Music1.wav` (Classic), `Music2.wav` (Laguna), `Music3.wav` (Tramonto); `Music.wav` resta come riserva se ne manca uno.

Generazione: prompt Menu / Classic / Lagoon / Vegas in `make_sfx.mjs` (`--music`). **I crediti ElevenLabs sono finiti dopo i due take del menu** (quota 10000 del piano), quindi per i mondi si è scelto tra i take già generati (prompt A/B/C, stesso mondo sonoro). Criteri: (1) salto alla giunzione fine→inizio < 3× il passo medio tra campioni (nessun clic), (2) livello del primo e dell'ultimo mezzo secondo entro 2 dB (niente scalino al giro), (3) livello stabile o con una variazione periodica di frase, (4) carattere del prompt vicino al mondo. Tutti normalizzati a -16.7 dB RMS (= `Music.wav` di prima).

| Brano | Take | Giunzione | Inizio/fine | Carattere |
|---|---|---|---|---|
| Menu | Menu2 | 1.4× | -16.6 / -15.4 | organo morbido e pad, il più costante (CV 0.04). Menu1 scartato: 6 dB di scalino alla giunzione |
| Mondo 1 Classic | A1 (= vecchio `Music.wav`) | 0.9× | -20.1 / -17.0 | organo lounge "smoky card table": la sala classica tiene il brano già noto |
| Mondo 2 Laguna | B2 | 2.7× | -16.2 / -16.5 | "woozy", piano elettrico e synth ondeggiante: acqua. B1 scartato: 21 campioni saturi |
| Mondo 3 Tramonto | C1 | 1.6× | -15.6 / -17.0 | jazz-funk con basso groovy, pulsazione regolare ogni 5 s (2 battute): il più "Vegas" dei take. C2 scartato: 6 dB di scalino |

Da fare quando tornano i crediti: generare Classic / Lagoon / Vegas coi prompt dedicati (`node Tools/make_sfx.mjs --music Classic Lagoon Vegas`) e riascoltare: la scelta sopra è fatta con l'analisi, non con l'orecchio.

### 2.3 UI e feedback (famiglia "stilizzata, tonale")

Tonalità: tutto in Do maggiore; note ricorrenti Do-Mi-Sol-Do. Durate molto più corte di ora: il jingle lungo stanca al decimo restart.

| Kind | Tenere/Rifare | Prompt completo | Chiesta | Max | Infl. | Pitch | Vol |
|---|---|---|---|---|---|---|---|
| Click | Rifare: troppo generico. Un "tok" di legno/marimba corto, piacevole ripetuto | "Single short soft wooden 'tok' like a muted marimba note, clean and warm, UI button click, very short, dry, studio-recorded single sound" | 0.5 | 0.1 | 0.8 | 2 | 0.5 |
| Win | Rifare: troppo lungo e generico. Arpeggio ascendente di marimba + glockenspiel finale, 1 s | "Cheerful short victory jingle, marimba playing a quick rising C major arpeggio C E G C, ending with one bright glockenspiel note, playful, no drums, no bass, dry, studio-recorded, ends cleanly" | 1.5 | 1.1 | 0.75 | 0 | 0.8 |
| Fail | Rifare: due note giù, ma più leggere e bonarie (non punitive; restart frequente) | "Short gentle playful 'oops' sound, two soft descending pizzicato notes G then E, light and friendly, not sad, no bass, dry, studio-recorded, ends cleanly" | 1.0 | 0.6 | 0.75 | 0 | 0.6 |
| Crown | Rifare: deve distinguersi da Win ed essere più speciale, ma non più lungo | "Short golden reward sparkle, rising glockenspiel and celesta glissando ending on a high bright C chime with a soft shimmer, magical and rewarding, no drums, dry, studio-recorded, ends cleanly" | 1.5 | 1.2 | 0.75 | 0 | 0.8 |

### 2.4 Varianti Soft

- Esistenti: BallSoft, CushionSoft, CueSoft (già in tabella).
- **Altre che meritano una Soft**: nessuna obbligatoria. Candidata: **Pocket** (palla lenta che cade nella buca = "plop" senza rotolio), da fare solo se dopo l'ascolto il Pocket normale suona troppo forte con tiri deboli; prompt: "Slow billiard ball dropping softly into a pool pocket, small muted 'plup', quiet, very short, close-miked, dry, studio-recorded single hit", chiesta 0.5, max 0.3, infl. 0.8, pitch 3, vol 0.5. Kind modulari: no (la forza non è variabile).
- Soglia soft 0.25 (`Sfx.Soft`): invariata.

### 2.5 Note di mix e codice

- Pitch random: un solo numero per kind come in tabella. Raccomandazione: attivarlo solo per le famiglie fisiche e moduli; 0 per Portal/Win/Fail/Crown (sono tonali).
- Volume relativo = moltiplicatore sul volume base per kind, prima della scala per forza d'urto. Sfx master 0.7 come oggi.
- Collisioni palla-palla fitte (break): il limite 0.15 s e "solo il più forte per frame" sono già corretti; non servono altri limiti.
- Il runtime scarta le clip ancora forti dopo `Max`: i `Max` sopra sono sopra la durata naturale del suono generato, quindi non dovrebbero tagliare il corpo. Se una clip viene scartata, abbassare `trim` o rigenerare, non alzare `Max`.
- Controllo qualità per file generato (da fare a orecchio, 3 secondi per file): attacco entro 10 ms dall'inizio; nessuna coda udibile dopo -30 dB; niente volume ondeggiante; nessun rumore di fondo.

## 3. Musica

### 3.1 Direzione

- **Genere**: lounge-pop / bossa leggera con sapore "ukulele-marimba", stile musica da minigolf rilassato. Non lounge jazz scuro (stanca e suona "da hotel").
- **Tempo**: **96 bpm**. 12 battute in 4/4 durano esattamente 30.0 s, quindi il loop può coincidere con una frase musicale intera.
- **Tonalità**: Do maggiore (stessa degli jingle). Progressione semplice di 4 accordi ripetuta 3 volte (es. C – Am – F – G, poi variazione sull'ultima battuta che torna a C).
- **Strumenti**: ukulele o chitarra nylon pizzicata, marimba (melodia leggera), contrabbasso pizzicato morbido, spazzole sulla batteria / shaker, eventualmente un vibrafono sullo sfondo.
- **Umore**: sole, tranquillo, giocoso ma non energico; sfondo, non protagonista. Melodia semplice che non si fissa in testa (note lunghe, poco cantabile) per non stancare.
- **Resistenza al loop**: dinamica costante, nessuna "build", nessun assolo, melodia poco riconoscibile, registro medio-alto della marimba lasciato libero sotto i 500 Hz per il "tac" delle palle (contrabbasso solo discreto).
- **Da evitare**: voce/coro (anche "ooh"), drop o crescendo, stacchi improvvisi, finale con ritardando o riverbero lungo (rovina il loop), batteria pesante o kick forte (copre i colpi), sintetizzatori, campane di Natale, fischi.

### 3.2 Prompt alternativi (loop: true, duration_seconds 30)

Come rendere più musicale l'output di ElevenLabs SFX: dare tutti i dati insieme (genere, bpm, tonalità, strumenti, struttura), usare la parola "loop" con "same energy from start to finish", escludere con frasi positive ("instrumental only" invece di "no vocals" ripetuto), e descrivere la **funzione** ("background music for a relaxing mini golf game"). Prompt_influence più alto (0.8) riduce la deriva stilistica. Generare 4–6 take e scegliere quella con inizio e fine più simili.

- **Musica A (consigliata)**: "Relaxed instrumental lounge pop loop, 96 bpm, C major, plucked nylon ukulele strumming a four-chord pattern, soft marimba playing a simple gentle melody, warm pizzicato upright bass, brushed drums and shaker, sunny and playful, constant energy from start to finish, seamless loop, instrumental only"
- **Musica B (bossa)**: "Light bossa nova instrumental loop for a relaxing mini golf game, 96 bpm, C major, nylon string guitar fingerpicking, soft vibraphone melody, upright bass, quiet brushed drums, warm and laid back, steady dynamics, same energy throughout, seamless loop, instrumental only"
- **Musica C (più giocosa)**: "Playful cheerful acoustic loop, 96 bpm, C major, pizzicato strings and marimba trading short simple phrases, soft ukulele on the offbeat, light shaker, bouncy but calm, background music, no build, no ending, seamless loop, instrumental only"

Parametri: loop true, duration_seconds 30, prompt_influence 0.8.

### 3.3 Volume e integrazione

- Volume musica raccomandato: **0.20–0.25** con SFX a 0.7 (oggi 0.3: troppo alto, copre i colpi delle palle). Slider utente resta.
- Se la presa scelta ha un piccolo "salto" al giro: chiedere al programmatore un crossfade di ~0.3 s a fine loop in `Sfx.cs` (due AudioSource alternate), oppure correggere in post con un taglio a battuta (non è possibile da qui, i file non li creo).
- Ducking: non esiste. Raccomandazione: abbassare la musica del 30% per 1.5 s quando suonano Win/Crown (richiede codice in `Sfx.cs`; non indispensabile).

## 4. Azioni per chi implementa (non fatte qui)

1. `Tools/make_sfx.mjs`: togliere il suffisso comune, usare prompt, durate, `max` e `prompt_influence` della tabella; supporto a 3 prompt per kind (A/B/C).
2. `Sfx.cs`: aggiornare `MaxLength` per kind, aggiungere moltiplicatore volume e pitch random per kind, music a 0.2–0.25.
3. Dopo la rigenerazione: ascolto di ogni kind in gioco (non solo nel file) con musica attiva, per verificare il mascheramento.

## 5. Rischi aperti

- Qualità ElevenLabs non garantita da nessun prompt: aspettarsi 2–3 giri di rigenerazione per Cushion, Fan, Spikes e Gate.
- La musica "30 s loop" può non chiudere in modo perfetto: il crossfade nel codice è il piano di riserva.
- Il suono di Pocket, Land, Ball e Cue può rivelarsi accettabile al primo ascolto: in quel caso tenerli e risparmiare crediti.
