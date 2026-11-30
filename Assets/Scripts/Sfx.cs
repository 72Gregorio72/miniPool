using UnityEngine;

// Sound effects and background music from Resources/Audio (generated with ElevenLabs):
// one folder per kind (Ball, Cushion, Cue, Pocket) with any number of variants, picked at random, plus an optional <Kind>Soft folder
// for gentle hits (a soft hit sounds different, not just quieter: played quiet, a hard hit sounds far away). Ball/Cushion/Cue are recorded
// hits (Billiards Sound Pack), named low -> high pitched and picked by strength instead. Music = looping lounge track.
// Hits are collected per frame and the loudest of each kind plays once, so a break doesn't stack up dozens of voices.
// Online clients don't run the physics: the host sends the sounds of its simulation in the state (tap, MultiplayerGame.Online).
public class Sfx : MonoBehaviour
{
    // Boost..Gate = modules (Land = a flying ball touching down), Click..Crown = UI, Saw.. = the newer modules; clips made by Tools/make_sfx.mjs
    public enum Kind { Ball, Cushion, Cue, Pocket, Boost, Fan, Land, Portal, Bumper, Manhole, Spikes, Magnet, Button, Gate, Click, Win, Fail, Crown, Cannon,
        Saw, WormIn, WormOut, PenguinTake, PenguinPut, Splash, Lava, SpikesTimed, Vortex, Wind }
    // continuous module sounds (Resources/Audio/Loop/<Loop>.wav, seamless): held while a ball is on the module (Hold), faded in and out
    public enum Loop { Belt, Ice, Sand, Platform }

    const float SfxVolume = 0.7f, MusicVolume = 0.22f; // music under the ball clicks (0.3 covered them)
    const float Soft = 0.25f;     // below this a hit uses the soft variants
    // seconds before the same kind plays again (unless louder): a cue ball with follow keeps nudging the ball it stopped behind,
    // and those micro-contacts played every few frames buzz like a broken TV
    const float Repeat = 0.15f;
    // seconds kept of each kind (by Kind): the generated clips trail off in hiss that sounds like a broken TV
    static readonly float[] MaxLength = { 0.3f, 0.6f, 0.65f, 0.5f, 0.45f, 0.4f, 0.25f, 0.5f, 0.35f, 0.4f, 0.4f, 0.35f, 0.15f, 0.4f, 0.1f, 1.4f, 0.7f, 2.3f, 0.45f,
        0.45f, 0.55f, 0.35f, 0.45f, 0.3f, 0.45f, 0.6f, 0.25f, 0.5f, 0.45f };
    // by Kind (production/audio/sfx-e-musica/sfx-spec.md): loudness in the mix, and random pitch ± % (0 for the tonal ones, in key with the music)
    static readonly float[] Gain = { 0.85f, 0.75f, 0.8f, 0.8f, 0.6f, 0.6f, 0.65f, 0.6f, 0.7f, 0.65f, 0.7f, 0.6f, 0.6f, 0.65f, 0.5f, 0.7f, 0.45f, 0.8f, 0.7f,
        0.7f, 0.65f, 0.55f, 0.6f, 0.5f, 0.65f, 0.85f, 0.4f, 0.5f, 0.5f }; // Lava louder: its clips are ~4 dB under Spikes at the same peak
    static readonly float[] Pitch = { 4, 4, 3, 3, 5, 5, 4, 0, 5, 4, 3, 4, 3, 4, 2, 0, 0, 0, 5, 4, 4, 4, 3, 4, 5, 4, 4, 4, 5 };
    // by Loop: loudness at full hold; LoopFade = seconds to fade in / out (a ball crossing one tile shouldn't click it on and off)
    static readonly float[] LoopGain = { 0.35f, 0.3f, 0.35f, 0.25f };
    const float LoopFade = 0.25f, MusicFade = 1.2f; // MusicFade: crossfade between two tracks
    static Sfx inst;
    AudioSource[] sources; // one per kind: pitch is per source
    AudioSource music, fading; // fading = the track being crossfaded out
    AudioSource[] loops;
    AudioClip[][] clips, softClips;
    static int track = -1; // wanted music: -1 = menu, else a world (0-based); the playing one is `playing`
    int playing = int.MinValue;
    readonly float[] held = new float[System.Enum.GetValues(typeof(Loop)).Length];
    static readonly int KindCount = System.Enum.GetValues(typeof(Kind)).Length;
    readonly float[] pending = new float[KindCount], lastAt = new float[KindCount], lastVolume = new float[KindCount];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst == null) inst = new GameObject("Sfx").AddComponent<Sfx>();
    }

    // music level 0..1 from the settings screen (the master volume is AudioListener.volume)
    public static float Music
    {
        get => PlayerPrefs.GetFloat("MiniPool.music", 1);
        set { PlayerPrefs.SetFloat("MiniPool.music", value); PlayerPrefs.Save(); if (inst != null) inst.music.volume = MusicVolume * value; }
    }

    // strength 0..1 (clamped): how hard the hit is; no-op outside Play mode (EditMode tests run the physics too)
    // online (MultiplayerGame.Online): sees every sound played (kind, strength); false = don't play it here. The host records its physics' sounds
    // for the clients, a client mutes its own moving parts' sounds (the host's arrive in the state)
    public static System.Func<int, float, bool> tap;

    public static void Play(Kind kind, float strength)
    {
        if (!Application.isPlaying || inst == null || strength < 0.05f) return;
        if (tap != null && !tap((int)kind, strength)) return;
        inst.pending[(int)kind] = Mathf.Max(inst.pending[(int)kind], Mathf.Min(strength, 1));
    }

    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();

        var kinds = (Kind[])System.Enum.GetValues(typeof(Kind));
        clips = new AudioClip[kinds.Length][];
        softClips = new AudioClip[kinds.Length][];
        sources = new AudioSource[kinds.Length];
        for (int i = 0; i < kinds.Length; i++) sources[i] = gameObject.AddComponent<AudioSource>();
        StartCoroutine(LoadClips(kinds));

        music = gameObject.AddComponent<AudioSource>();
        fading = gameObject.AddComponent<AudioSource>();
        music.loop = fading.loop = true;
        loops = new AudioSource[held.Length];
        for (int i = 0; i < loops.Length; i++) { loops[i] = gameObject.AddComponent<AudioSource>(); loops[i].loop = true; }
    }

    /// <summary>Music for a world (0-based, its theme's track Music1..3) or the menu (-1): crossfades over MusicFade s.
    /// Rule: levels, editor and online = the world of the table's colors; menus = the menu track, except a world's level select (its room).</summary>
    public static void PlayMusic(int world) => track = world;

    /// <summary>Keeps a continuous module sound on this frame: level 0..1 per ball (summed, so more balls = louder). Never from Predict.</summary>
    public static void Hold(Loop loop, float level)
    {
        if (Application.isPlaying && inst != null) inst.held[(int)loop] += level;
    }

    /// <summary>Continuous sounds of a simulated level, once per frame after PoolPhysics.Simulate: belts carrying, a ball
    /// sliding on ice / ploughing through sand (by its speed), riding a platform.</summary>
    public static void Loops(LevelBuilder.Level lv)
    {
        if (!Application.isPlaying || inst == null) return;
        foreach (var b in lv.balls)
        {
            if (!b.gameObject.activeSelf || b.falling || b.airborne || b.loaded > 0) continue;
            var p = b.transform.position;
            var sheet = lv.Sheet(p);
            if (b.carried) Hold(Loop.Belt, 0.6f);
            if (sheet.PlatformAt(p) != null) Hold(Loop.Platform, 0.6f);
            float speed = new Vector2(b.v.x, b.v.z).magnitude;
            if (speed < 0.1f) continue;
            foreach (var (c, _) in sheet.ModulesAt(p))
                if (c == 'I') Hold(Loop.Ice, 0.2f + speed / 8);
                else if (c == 'M' || c == LevelBuilder.Worm) Hold(Loop.Sand, 0.2f + speed / 4);
        }
    }

    /// <summary>A ball entering cell `to` from `from` (PoolPhysics.Modules, never in Predict): the swirl of a vortex and the gust of a
    /// wind fan, only coming from outside them (a row of vortices plays once). felt = the modules at p.</summary>
    public static void Entered(LevelBuilder.Level lv, Ball b, Vector3 p, Vector2Int from, System.Collections.Generic.List<(char c, float angle)> felt)
    {
        static bool Swirl(System.Collections.Generic.List<(char c, float angle)> f) => f.Exists(m => m.c == LevelBuilder.Vortex || m.c == LevelBuilder.VortexCcw);
        var back = new Vector3(from.x, p.y, from.y);
        if (Swirl(felt) && !Swirl(lv.ModulesAt(back))) Play(Kind.Vortex, 0.4f + new Vector2(b.v.x, b.v.z).magnitude / 15); // felt is reused by ModulesAt: read first
        if (lv.WindAt(p) != Vector3.zero && lv.WindAt(back) == Vector3.zero) Play(Kind.Wind, 0.7f);
    }

    // one kind per frame: decoding, trimming and normalizing every clip in Awake was a startup hitch growing with each sound added
    System.Collections.IEnumerator LoadClips(Kind[] kinds)
    {
        for (int i = 0; i < kinds.Length; i++)
        {
            clips[i] = Load("Audio/" + kinds[i], MaxLength[i], i <= (int)Kind.Cue);
            softClips[i] = Load("Audio/" + kinds[i] + "Soft", MaxLength[i]);
            yield return null;
        }
        for (int i = 0; i < loops.Length; i++) loops[i].clip = Resources.Load<AudioClip>("Audio/Loop/" + (Loop)i); // seamless loops: never trimmed
    }

    // shortcut: Resources.Load of a 30 s track decompresses it on the spot (a short hitch on the first switch to it); stream them if it shows
    void UpdateMusic()
    {
        float full = MusicVolume * Music, step = full * Time.unscaledDeltaTime / MusicFade;
        if (track != playing)
        {
            playing = track;
            var clip = Resources.Load<AudioClip>(track < 0 ? "Audio/MusicMenu" : "Audio/Music" + (track % Worlds.Themes.Length + 1))
                ?? Resources.Load<AudioClip>("Audio/Music"); // the old single track
            if (clip != music.clip)
            {
                (music, fading) = (fading, music);
                music.clip = clip;
                music.volume = 0;
                if (clip != null) music.Play();
            }
        }
        music.volume = Mathf.MoveTowards(music.volume, full, step);
        fading.volume = Mathf.MoveTowards(fading.volume, 0, step);
        if (fading.volume == 0 && fading.isPlaying) fading.Stop();
    }

    void LateUpdate()
    {
        UpdateMusic();
        for (int i = 0; i < loops.Length; i++)
        {
            var src = loops[i];
            float want = Mathf.Min(held[i], 1);
            held[i] = 0;
            if (src.clip == null) continue;
            src.volume = Mathf.MoveTowards(src.volume, want * LoopGain[i] * SfxVolume, LoopGain[i] * SfxVolume * Time.unscaledDeltaTime / LoopFade);
            src.pitch = 0.9f + 0.2f * want; // faster = a little higher
            if (src.volume > 0 && !src.isPlaying) src.Play();
            else if (src.volume == 0 && src.isPlaying) src.Stop();
        }
        for (int i = 0; i < pending.Length; i++)
        {
            float s = pending[i];
            pending[i] = 0;
            if (s <= 0 || clips[i] == null || Time.unscaledTime - lastAt[i] < Repeat && s <= lastVolume[i]) continue;
            bool soft = s < Soft && softClips[i].Length > 0;
            var set = soft ? softClips[i] : clips[i];
            if (set.Length == 0) continue;
            // each set covers its own range of strength: soft variants quiet, hard ones loud
            float lo = !soft && softClips[i].Length > 0 ? Soft : 0, hi = soft ? Soft : 1, t = Mathf.InverseLerp(lo, hi, s);
            float volume = soft ? Mathf.Lerp(0.2f, 0.6f, t) : Mathf.Lerp(lo > 0 ? 0.6f : 0.4f, 1, t);
            // Ball/Cushion/Cue variants are named low -> high pitched (recorded hits, cut by brightness): a harder hit picks a higher one,
            // ± half a step so equal hits still vary; the others are random
            var clip = i <= (int)Kind.Cue
                ? set[Mathf.Clamp(Mathf.RoundToInt(s * (set.Length - 1) + Random.Range(-0.5f, 0.5f)), 0, set.Length - 1)]
                : set[Random.Range(0, set.Length)];
            sources[i].pitch = 1 + Random.Range(-Pitch[i], Pitch[i]) / 100;
            sources[i].PlayOneShot(clip, volume * Gain[i] * SfxVolume);
            lastAt[i] = Time.unscaledTime; // the pause menu stops Time.time
            lastVolume[i] = s;
        }
    }

    static AudioClip[] Load(string path, float maxSeconds, bool keepTail = false)
    {
        var all = Resources.LoadAll<AudioClip>(path);
        System.Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name)); // LoadAll order isn't guaranteed; graded kinds need it
        return System.Array.FindAll(System.Array.ConvertAll(all, c => Clean(c, maxSeconds, keepTail)), c => c != null);
    }

    // Trims by loudness over 5 ms windows: starts at the attack, ends where the sound drops below -24 dB of its loudest part
    // (the low hiss after it is cut), fades the end and brings every variant to the same peak, so they all match.
    // A clip still loud after `maxSeconds` has noise in it (sounds like a broken TV): skipped (null) with a warning.
    static AudioClip Clean(AudioClip c, float maxSeconds, bool keepTail)
    {
        int ch = c.channels, n = c.samples, win = Mathf.Max(1, c.frequency / 200);
        var d = new float[n * ch];
        if (!c.GetData(d, 0)) return c; // shortcut: needs "Decompress On Load" (the mp3 default); streamed clips stay as they are
        int windows = (n + win - 1) / win;
        var rms = new float[windows];
        float peak = 0, loudest = 0;
        for (int w = 0; w < windows; w++)
        {
            float sum = 0;
            int from = w * win * ch, to = Mathf.Min(n, (w + 1) * win) * ch;
            for (int i = from; i < to; i++) { sum += d[i] * d[i]; peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
            rms[w] = Mathf.Sqrt(sum / (to - from));
            loudest = Mathf.Max(loudest, rms[w]);
        }
        if (loudest == 0) return null;
        int start = 0, end = windows - 1;
        while (rms[start] < 0.1f * loudest) start++;
        if (!keepTail) while (rms[end] < 0.06f * loudest) end--; // recorded hits (Ball/Cushion/Cue) come with their own faded tail
        int first = Mathf.Max(0, start * win - c.frequency / 1000), frames = Mathf.Min(n, (end + 1) * win) - first; // 1 ms before the attack
        if (frames > maxSeconds * c.frequency)
        {
            Debug.LogWarning($"[Sfx] {c.name}: still loud after {maxSeconds}s (noise), skipped");
            return null;
        }
        int fade = keepTail ? 1 : Mathf.Max(1, frames / 3); // the tail decays instead of stopping dead
        var o = new float[frames * ch];
        for (int f = 0; f < frames; f++)
            for (int k = 0; k < ch; k++)
                o[f * ch + k] = d[(first + f) * ch + k] * (0.9f / peak) * Mathf.Min(1, (frames - f) / (float)fade);
        var clip = AudioClip.Create(c.name, frames, ch, c.frequency, false);
        clip.SetData(o, 0);
        return clip;
    }
}
