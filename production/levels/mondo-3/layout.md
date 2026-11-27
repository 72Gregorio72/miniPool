# Mondo 3 — "Tramonto" (Las Vegas Classic), livelli 31–45

I livelli si generano con `python Tools/make_world3.py [numeri]` (griglie e oggetti in coordinate di casella: x da sinistra, z dal basso). Modificare lo script, non i `.txt` a mano; dopo averli ritoccati nell'Editor Livelli il `.txt` diventa la fonte e lo script va allineato o abbandonato.

## Tema

Panno rosa scuro (0.62, 0.18, 0.28), più scuro dei moduli rossi (pulsante, calamita, spine) così restano leggibili; legno prugna e oro, cielo al tramonto. Sala: la stessa sala classica coi colori di Las Vegas (`Hall.Vegas`, `LevelBuilder.VegasLook`): parquet prugna, tappeto corallo con bordo oro, carta da parati magenta. Il vecchio tema "Oceano" scala a mondo 4.

## Moduli nuovi

| Char | Modulo | Regola | Parametri (`PoolPhysics` / prefab) |
|------|--------|--------|-------------------------------------|
| `~` | Vortice | La palla in movimento curva in senso orario (visto dall'alto) **sempre sullo stesso cerchio**, raggio mezza casella, qualunque sia la velocità. Una casella entrata dal centro di un lato = curva di 90° (esce dal centro del lato accanto); colonna di due = inversione a U spostata di una corsia; tre in L = giro della morte (svolta a sinistra). Ferma non la tocca. | `VortexRadius` 0.5 (`VortexModule.radius`) |
| `(` | Cannone | Come la spinta si arma entrando; al centro la palla entra nella canna (sparisce per `CannonLoad` 0.35 s, ferma, niente urti), poi esce dalla bocca su un arco fisso alto `CannonHeight` che atterra `CannonRange` caselle dal centro del cannone, **qualunque fosse la sua velocità**. Rinculo della canna, fumo, suono `Cannon`. Scavalca sponde, blocchi e vuoti; un cannone su cui atterra la palla spara di nuovo. | `CannonRange` 4, `CannonHeight` 1.6 (`CannonModule`: gittata, altezza, rinculo); modelli `CannonCarriage` (affusto con ruote) + `CannonBarrel` (canna, alzata `CannonElevation` 35°) |

Perché raggio fisso e non velocità angolare fissa: con la velocità angolare lo spostamento dell'inversione era 2v/ω, e il livello diventava "indovina la forza" (finestra 7–8 su 4–16 nel primo livello). Col raggio fisso ogni forza da 7 in su vince il livello 31.

## Progressione

I primi tre livelli presentano i moduli nuovi con un tiro solo; dal 34 sono puzzle a più tiri (fino a 6) che mescolano i moduli dei mondi 1 e 2. Attrezzi ricorrenti:
- **palla grigia** `*`: si colpisce per non fare fallo (atterrando da un cannone, dentro un portale) o si manda sul pulsante;
- **tombino** `W` come "stazione": prende la palla al centro e la tiene, così ogni tiro la porta avanti di una stazione; la bianca che la colpisce si ferma lì al suo posto, già in linea per il tiro dopo;
- **pulsante con sabbia sopra** (`sopra x z M`): la palla mandata lì si ferma e tiene giù i cancelli.

| Liv | Palla | Nome | Moduli | Idea | Par |
|----|----|------|--------|------|----|
| 31 | 1 | Gorgo | `~` | inversione a U: la palla torna una corsia più in basso, nella buca | 1 |
| 32 | 2 | Curva | `~` | una casella = curva di 90° in un tavolo a L | 1 |
| 33 | 3 | Salto | `(` | cannone sopra il vuoto | 1 |
| 34 | 4 | Interruttore | `G` `K` `M` `*` | la grigia nella nicchia del pulsante, poi la 4 oltre i cancelli | 2 |
| 35 | 5 | Ritorno | `~` `P` `W` | i vortici riportano la bianca sulla corsia bassa; il tombino ingoia la 5, secondo giro per imbucarla | 2 |
| 36 | 6 | Zavorra | `(` `M` `*` | da sola la bianca atterrerebbe senza colpire niente: si porta dietro la grigia | 2 |
| 37 | 7 | Arcipelago | `(` `*` | due cannoni di isola in isola, ogni atterraggio su una grigia, poi la 7 | 3 |
| 38 | 8 | Miccia | `(` `K` `G` `M` `*` | la grigia col cannone sul pulsante dell'isolotto, poi la 8 oltre i cancelli | 2 |
| 39 | 9 | Ascensore | `(` `M` `*` piani | il cannone porta la 9 e la bianca sulla terrazza, la buca è lassù | 2 |
| 40 | 10 | Tombini | `~` `W` | anello a una corsia, la 10 avanza di un tombino a tiro | 3 |
| 41 | 11 | Posta aerea | `T` `Y` `K` `G` `M` `*` | la grigia nel portale blu esce nella stanza chiusa, sul pulsante: i cancelli si aprono | 2 |
| 42 | 12 | Stazioni | `(` `W` `~` | la 12 col cannone sulla corsia, la bianca la segue, poi intorno alla curva | 3 |
| 43 | 13 | Chiusa | `(` `K` `G` `W` `~` | la grigia sul pulsante dell'isolotto, poi la 13 fuori dal recinto, tombino per tombino | 4 |
| 44 | 14 | High Roller | `(` `W` `T` `Y` | cannone, la 14 nel portale, la bianca la segue, quattro tombini fino alla buca | 5 |
| 45 | 15 | Jackpot | `W` `T` `Y` `K` `G` `(` `~` | grigia nel portale sul pulsante, cannone oltre i cancelli, la 15 per cinque tombini e due vortici | 6 |

## Verifica

Ogni livello ha una soluzione robusta a ±10% di forza: trovata da `LevelSolverTests` o, per i livelli lunghi, scritta a mano in `Temp/trace` (la traccia scrive `ROBUST` se tiene). Soluzioni di riferimento in fondo a `Tools/make_world3.py`. Da guardare giocando: leggibilità del panno rosa coi moduli, quanto è chiara la direzione del cannone, se l'atterraggio a ~9 u/s sembra troppo violento.
