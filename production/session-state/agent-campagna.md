# agent-campagna (livelli segreti, valute, replay)

Fatto: Worlds secret (101..103), Rules (Reward secret, SecretOpen, Crowns) + RulesTests, GameManager (levels senza segreti, Count/CrownTotal/SecretOpen, Reward), BallArt (Req.Secret, 3 skin a pallini, 3 stecche), GameUI.cs (Open, ShowLevels, BuildWorld→SecretBall/ReplayButton, Select nome, Grow, frecce, Wallet, SaveReplayButton), Portrait SecretPos, Replay.cs.
Prossimo: GameUI.Secret.cs (SecretBall, SecretScale, Wallet), GameUI.Replay.cs (ReplayButton, SaveReplayButton, ShowReplays, ReplayBar, onReplay, saveReplay), GameManager partial + GameManager.Replay.cs + hook (Load 'l', Simulate 'd', EndShot 'e', Undo/Back, shoot), ReplayTests, livelli 101-103, LevelEditorWindow (Nuovo/label), en.txt, CLAUDE.md, TODO.md, smoke, test, solver, screenshot.

## 2
Fatto anche: GameUI.Secret.cs, GameUI.Replay.cs, GameManager.Replay.cs + hook, ReplayTests, LevelEditorWindow, livelli 101-103 (prima bozza). Smoke PASS, Rules/Worlds/Levels/Replay test PASS (37).
Prossimo: solver 101 102 103 (Temp/solve, poi cancellarlo), screenshot RoomShotTests, en.txt, CLAUDE.md, TODO.md.
