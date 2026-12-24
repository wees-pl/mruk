using System.Buffers.Binary;

namespace Mruk.Core;

/// <summary>How he talks when he answers a quick task.</summary>
public enum Speech
{
    /// <summary>Quick chatter made with ElevenLabs. Ready-made files that come with the app.</summary>
    Voice1,
    /// <summary>Quick chatter: bi bi bi bip.</summary>
    Synth1,
    /// <summary>His own name, slowly and in pieces.</summary>
    Synth2,
    Off,
}

/// <summary>
/// The language of the characters: either quick chatter, "bi bi bi bip bip bi", or their own names in bits and pieces. A small model of a voice says
/// it: a buzz or a breath goes through the resonances of a mouth, which move from one sound to the next.
/// Only <see cref="Speech.Voice1"/> is not calculated. It comes from files made with ElevenLabs.
/// </summary>
public static class Babble
{
    /// <summary>How many different things everyone can say.</summary>
    public static int Phrases(Speech speech) => speech switch { Speech.Voice1 or Speech.Synth1 => 5, Speech.Synth2 => 3, _ => 0 };

    public const double Loudness = 0.20;
    /// <summary>Values per second in <see cref="Movement"/>.</summary>
    public const int MovesPerSecond = 20;

    /// <summary>One blip, or a piece of a name.</summary>
    /// <param name="Sounds">One letter for each sound, as in <see cref="Letters"/>.</param>
    /// <param name="From">Pitch at the start, where 1 is his usual one.</param>
    /// <param name="Length">Of the vowel.</param>
    /// <param name="Rest">Silence after it, in seconds.</param>
    private readonly record struct Syllable(string Sounds, double From, double To, double Length = 1, double Rest = 0);

    /// <param name="Pitch">In hertz.</param>
    /// <param name="Mouth">Above 1 is smaller than a grown man's, so all resonances are higher.</param>
    /// <param name="Breath">0 only buzzes, 1 only whispers.</param>
    /// <param name="Pace">Above 1 is slower.</param>
    private sealed record Voice(double Pitch, double Mouth, double Breath, double Pace, double Wobble, double Rough);

    /// <summary>What everyone does differently in quick and in slow speech.</summary>
    /// <param name="Lips">Seconds in which the mouth gets to the next sound.</param>
    /// <param name="Cords">Seconds in which the voice comes and goes.</param>
    /// <param name="Ticks">The clockwork ticks between words.</param>
    private sealed record Manner(double Lips, double Cords, double Echo, bool Ticks);

    private static readonly Manner Quick = new(0.008, 0.004, 0.26, Ticks: true), Slow = new(0.013, 0.006, 0.42, Ticks: false);

    private static Voice QuickVoice(Skin skin) => skin switch
    {
        // A small flame: the highest, the quickest and a little hoarse.
        Skin.Ognik => new(400, 1.35, 0.12, 0.49, 0, 0.030),
        // Mostly air, and in less of a hurry.
        Skin.Zjawa => new(300, 1.20, 0.42, 0.60, 0.015, 0.004),
        // Square waves on a scale.
        Skin.Piksel => new(330, 1.20, 0.02, 0.50, 0, 0),
        // Round and wooden.
        _ => new(225, 1.18, 0.05, 0.53, 0, 0.010),
    };

    /// <summary>What he strings together. The open ones run on, and a closed one ends a word or trips over itself in the middle.</summary>
    private static (string[] Open, string[] Closed) Blips(Skin skin) => skin switch
    {
        Skin.Ognik => (["bi", "bi", "bi", "ni"], ["bip", "nik"]),
        Skin.Zjawa => (["vi", "va", "bi", "ja"], ["vip", "vap"]),
        Skin.Piksel => (["pi", "bi", "pi", "bi"], ["pip", "pik"]),
        _ => (["bi", "ba", "bi", "ta"], ["bap", "bip", "tap"]),
    };

    /// <summary>
    /// A sentence without words. What makes it sound like talking: words of uneven length, no two neighbours on the same pitch, a melody that
    /// sinks, and a last blip that is longer and says whether it was a question.
    /// </summary>
    private static Syllable[] Chatter(Skin skin, int phrase)
    {
        // The same every time for the same phrase.
        var dice = new Random(1000 * (int)skin + phrase + 1);
        var (open, closed) = Blips(skin);
        // How many blips in each word.
        int[] words = phrase switch { 0 => [5, 1, 4, 3], 1 => [2, 6, 3, 2], 2 => [1, 1, 6, 2, 4], 3 => [3, 4, 1, 5], _ => [7, 2, 4] };
        var question = phrase is 1 or 3;
        var (total, said, last) = (words.Sum(), 0, 1.0);
        var blips = new List<Syllable>();
        for (var w = 0; w < words.Length; w++)
            for (var i = 0; i < words[w]; i++, said++)
            {
                var (ends, final) = (i == words[w] - 1, said == total - 1);
                var stop = ends ? dice.NextDouble() < 0.7 : dice.NextDouble() < 0.2;
                var from = 0.0;
                do from = (1.14 - 0.22 * said / total) * Math.Pow(2, dice.Next(-3, 5) / 12.0 * (i == 0 ? 1.2 : 0.8));
                while (Math.Abs(from / last - 1) < 0.05);
                last = from;
                var to = from * (final ? question ? 1.45 : 0.72 : 0.94 + 0.12 * dice.NextDouble());
                var length = (final ? 1.7 : 0.75 + 0.35 * dice.NextDouble()) * (stop && !final ? 0.8 : 1);
                var rest = final ? 0 : ends ? 0.075 + 0.06 * dice.NextDouble() : stop ? 0.030 : 0.024;
                var sounds = stop ? closed[dice.Next(closed.Length)] : open[dice.Next(open.Length)];
                blips.Add(new(sounds, from, to, length, rest));
            }
        return [.. blips];
    }

    private static Voice SlowVoice(Skin skin) => skin switch
    {
        // A small flame: high, quick and a little hoarse.
        Skin.Ognik => new(305, 1.27, 0.16, 0.92, 0.012, 0.035),
        // Mostly air, and in no hurry.
        Skin.Zjawa => new(228, 1.15, 0.58, 1.45, 0.030, 0.004),
        // Square waves on a scale.
        Skin.Piksel => new(208, 1.10, 0.02, 1.15, 0, 0),
        // Round and wooden.
        _ => new(158, 1.10, 0.05, 1.05, 0.010, 0.010),
    };

    private static Syllable[] NameIn(Skin skin, int phrase) => (skin, phrase) switch
    {
        // Ognik: og-nik. Short words that fall, because he grumbles.
        (Skin.Ognik, 0) => [new("og", 1.12, 1.05), new("Nik", 1.0, 0.82, 1, 0.13), new("og", 1.0, 1.0, 0.8, 0.05), new("og", 1.0, 1.05, 0.8), new("Nik", 1.25, 0.85, 1.5)],
        (Skin.Ognik, 1) => [new("Nik", 1.1, 1.1, 0.7, 0.05), new("Nik", 1.1, 1.0, 0.7, 0.10), new("og", 0.95, 1.0), new("Nik", 1.05, 1.42, 1.5, 0.22), new("og", 1.15, 1.0), new("Nik", 0.9, 0.75, 1.3)],
        (Skin.Ognik, _) => [new("ooog", 0.9, 1.25, 0.8), new("Nik", 1.4, 1.1, 1, 0.16), new("og", 1.1, 1.05, 0.8), new("Ni", 1.1, 1.1, 0.7), new("og", 1.2, 1.1, 0.8), new("Nik", 1.3, 0.8, 1.5)],

        // Zjawa: zja-wa. Long and polite.
        (Skin.Zjawa, 0) => [new("zja", 0.95, 1.2, 1.3), new("va", 1.15, 0.9, 1.5, 0.12), new("va", 1.0, 1.1, 0.8), new("zja", 1.2, 1.05), new("va", 1.0, 0.8, 1.7)],
        (Skin.Zjawa, 1) => [new("zja", 1.0, 1.05, 0.9), new("va", 1.1, 1.5, 1.7, 0.2), new("zja", 1.3, 1.1, 1.1), new("va", 1.0, 0.85, 1.6)],
        (Skin.Zjawa, _) => [new("va", 1.0, 1.0, 0.7), new("va", 1.12, 1.12, 0.7), new("zja", 1.2, 1.4, 1.5), new("va", 1.35, 1.0, 1.4, 0.1), new("zja", 1.0, 1.1, 0.9), new("va", 1.0, 0.8, 1.6)],

        // Piksel: pik-sel. A tune more than a sentence.
        (Skin.Piksel, 0) => [new("pik", 1.0, 1.0, 1.2), new("sel", 1.26, 1.26, 1.2, 0.09), new("pik", 1.5, 1.5, 0.7, 0.03), new("pik", 1.5, 1.5, 0.7, 0.03), new("pik", 1.26, 1.26), new("sel", 1.0, 1.0, 1.5)],
        (Skin.Piksel, 1) => [new("sel", 1.0, 1.0, 0.8, 0.04), new("sel", 1.12, 1.12, 0.8, 0.1), new("pik", 1.26, 1.26), new("sel", 1.5, 2.0, 1.4, 0.18), new("pik", 1.5, 1.5), new("sel", 1.0, 1.0, 1.4)],
        (Skin.Piksel, _) => [new("pi", 1.0, 1.0, 0.7), new("pi", 1.26, 1.26, 0.7), new("pik", 1.5, 1.5), new("sel", 2.0, 1.5, 1.2, 0.12), new("pik", 1.12, 1.12), new("sel", 1.5, 1.5, 1.6)],

        // Kasztan: kasz-tan. Friendly and a little too eager.
        (_, 0) => [new("kaS", 1.05, 1.15), new("tan", 1.1, 0.88, 1.1, 0.14), new("kaS", 1.1, 1.1, 0.8, 0.05), new("kaS", 1.0, 1.15, 0.8), new("tan", 1.3, 0.8, 1.5)],
        (_, 1) => [new("tan", 1.0, 1.0, 0.7, 0.03), new("tan", 1.1, 1.05, 0.7, 0.1), new("kaS", 1.0, 1.1), new("tan", 1.15, 1.6, 1.4, 0.22), new("kaS", 1.2, 1.05), new("tan", 0.95, 0.78, 1.4)],
        _ => [new("kaS", 1.3, 1.4, 1.2), new("tan", 1.45, 1.05, 1.2, 0.13), new("ta", 1.0, 1.0, 0.7), new("ta", 1.1, 1.1, 0.7), new("kaS", 1.2, 1.2, 0.9), new("tan", 1.3, 0.82, 1.5)],
    };

    /// <summary>One sound of speech: how long it takes, the first three resonances, and how much there is of each source.</summary>
    /// <param name="Hiss">Noise at the teeth or the palate, around <paramref name="HissPitch"/>.</param>
    private readonly record struct Part(double Seconds, double F1, double F2, double F3, double Buzz, double Hiss = 0, double HissPitch = 3000, double Aspirated = 0, bool Vowel = false);

    /// <summary>S is sz and N is a soft n, as in Polish. A stop is a silence, a burst and a puff of air.</summary>
    private static readonly Dictionary<char, Part[]> Letters = new()
    {
        ['a'] = [new(0.115, 750, 1280, 2550, 1, Vowel: true)],
        ['i'] = [new(0.110, 290, 2250, 2950, 1, Vowel: true)],
        ['e'] = [new(0.105, 560, 1780, 2550, 0.95, Vowel: true)],
        ['o'] = [new(0.115, 530, 900, 2500, 1, Vowel: true)],
        ['j'] = [new(0.055, 280, 2200, 2950, 0.7)],
        ['l'] = [new(0.070, 350, 1250, 2700, 0.6)],
        ['n'] = [new(0.075, 270, 1500, 2500, 0.45)],
        ['N'] = [new(0.080, 270, 2100, 2800, 0.45)],
        ['v'] = [new(0.060, 300, 1050, 2300, 0.45, 0.05, 4200)],
        ['z'] = [new(0.090, 270, 1650, 2550, 0.40, 0.28, 5600)],
        ['s'] = [new(0.105, 330, 1650, 2550, 0, 0.55, 5400)],
        ['S'] = [new(0.115, 380, 1650, 2300, 0, 0.75, 2900)],
        ['p'] = [new(0.055, 300, 900, 2200, 0), new(0.012, 300, 1300, 2300, 0, 0.35, 900), new(0.022, 300, 2100, 2800, 0, Aspirated: 0.5)],
        ['t'] = [new(0.050, 350, 1700, 2600, 0), new(0.012, 400, 1700, 2600, 0, 0.75, 4300), new(0.014, 550, 1500, 2600, 0, Aspirated: 0.35)],
        ['b'] = [new(0.036, 240, 900, 2200, 0.10), new(0.010, 280, 1200, 2300, 0.3, 0.25, 1000)],
        ['g'] = [new(0.045, 240, 1500, 2200, 0.16), new(0.012, 260, 1900, 2400, 0.2, 0.3, 2100)],
        ['k'] = [new(0.050, 320, 1900, 2350, 0), new(0.020, 350, 1850, 2350, 0, 1.1, 2100), new(0.022, 500, 1600, 2450, 0, Aspirated: 0.4)],
    };

    /// <summary>One phrase, at <see cref="Sounds.Rate"/>.</summary>
    public static double[] Samples(Speech speech, Skin skin, int phrase)
    {
        if (speech == Speech.Voice1) return FromFile(skin, phrase);
        var (voice, manner, words) = speech == Speech.Synth2
            ? (SlowVoice(skin), Slow, NameIn(skin, phrase))
            : (QuickVoice(skin), Quick, Chatter(skin, phrase));
        var score = Score(words, voice);
        const double Tail = 0.08;
        var data = new double[(int)((score[^1].End + Tail) * Sounds.Rate)];
        var noise = new Random(11);

        // Everything glides to its next value: the mouth slowly, the sources quickly.
        var (f1, f2, f3) = (new Glide(manner.Lips, score[0].Part.F1), new Glide(manner.Lips, score[0].Part.F2), new Glide(manner.Lips, score[0].Part.F3));
        var (buzz, hiss, air, tone, tuned) = (new Glide(manner.Cords), new Glide(0.0025), new Glide(0.004), new Glide(0.012, score[0].From), new Glide(0.02, 3000));
        Resonator r1 = new(), r2 = new(), r3 = new(), r4 = new(), r5 = new(), teeth = new();
        double phase = 0, soft = 0, drift = 0, last = 0;

        for (int i = 0, at = 0; i < data.Length; i++)
        {
            var t = i / (double)Sounds.Rate;
            while (at < score.Count - 1 && t >= score[at].End) at++;
            var (begin, end, part, from, to) = score[at];
            if (t >= end) part = part with { Buzz = 0, Hiss = 0, Aspirated = 0 };

            var pitch = tone.To(from + (to - from) * Math.Clamp((t - begin) / (end - begin), 0, 1)) * voice.Pitch;
            // Piksel only knows the notes of the piano.
            if (skin == Skin.Piksel) pitch = 440 * Math.Pow(2, Math.Round(12 * Math.Log2(pitch / 440)) / 12);
            if (i % 200 == 0) drift = noise.NextDouble() * 2 - 1;
            pitch *= 1 + voice.Wobble * Math.Sin(2 * Math.PI * 5.4 * t) + voice.Rough * drift;
            var step = pitch / Sounds.Rate;
            phase = (phase + step) % 1;

            // A saw is close to what vocal cords do. Taking away a second one makes it more of a square wave.
            var cords = skin == Skin.Piksel ? Saw(phase, step) - 0.6 * Saw((phase + 0.5) % 1, step) : Saw(phase, step);
            soft += 0.55 * (cords - soft);
            var white = noise.NextDouble() * 2 - 1;
            var voiced = buzz.To(part.Buzz);
            var source = voiced * ((1 - voice.Breath) * soft + voice.Breath * 0.9 * white * (0.65 + 0.35 * Math.Sin(2 * Math.PI * phase)))
                + air.To(part.Aspirated) * white * 0.5;

            if (i % 16 == 0)
            {
                r1.Tune(f1.Now * voice.Mouth, 80);
                r2.Tune(f2.Now * voice.Mouth, 100);
                r3.Tune(f3.Now * voice.Mouth, 150);
                r4.Tune(3500 * voice.Mouth, 250);
                r5.Tune(4500 * voice.Mouth, 350);
                teeth.Tune(tuned.Now * Math.Sqrt(voice.Mouth), tuned.Now * 0.35);
            }
            f1.To(part.F1);
            f2.To(part.F2);
            f3.To(part.F3);
            if (part.Hiss > 0) tuned.To(part.HissPitch);
            var throat = r5.Next(r4.Next(r3.Next(r2.Next(r1.Next(source)))));
            // The difference takes away the low part of the noise.
            var spray = teeth.Next(white * hiss.To(part.Hiss));
            data[i] = throat + 1.1 * (spray - last);
            last = spray;
        }

        data = Dress(skin, data, score, manner);
        // Evens out the loud vowels, so that the quiet sounds can be heard too.
        var top = data.Max(Math.Abs);
        for (var i = 0; i < data.Length; i++) data[i] = Math.Tanh(2.2 * data[i] / top);
        for (var i = 0; i < data.Length; i++) data[i] *= Math.Min(1, Math.Min(i / 100.0, (data.Length - 1 - i) / 800.0));
        var peak = data.Max(Math.Abs);
        for (var i = 0; i < data.Length; i++) data[i] *= Loudness / peak;
        return data;
    }

    /// <summary>What the voice comes out of.</summary>
    private static double[] Dress(Skin skin, double[] dry, List<Moment> score, Manner manner)
    {
        switch (skin)
        {
            case Skin.Ognik:
            {
                // A lamp glass that rings along, and sparks.
                Resonator glass = new(), rim = new();
                glass.Tune(2440, 25);
                rim.Tune(4310, 40);
                var (sparks, spark, level) = (new Random(5), 0.0, 0.0);
                return [.. dry.Select(v =>
                {
                    level += 0.002 * (Math.Abs(v) - level);
                    spark = sparks.NextDouble() < 0.0003 ? sparks.NextDouble() : spark * 0.93;
                    return v + 0.8 * level * spark + 0.010 * glass.Next(v) + 0.008 * rim.Next(v);
                })];
            }
            case Skin.Zjawa:
            {
                // An empty room. Every echo is duller than the one before.
                var wet = new double[dry.Length + (int)(0.55 * Sounds.Rate)];
                var (delay, dull) = ((int)(0.135 * Sounds.Rate), 0.0);
                for (var i = 0; i < wet.Length; i++)
                {
                    dull += 0.22 * ((i >= delay ? wet[i - delay] : 0) - dull);
                    wet[i] = (i < dry.Length ? dry[i] : 0) + manner.Echo * dull;
                }
                return wet;
            }
            case Skin.Piksel:
            {
                // An old game console: fewer samples, and few steps of loudness.
                var peak = dry.Max(Math.Abs);
                var held = 0.0;
                return [.. dry.Select((v, i) => held = i % 3 == 0 ? Math.Round(v / peak * 32) / 32 : held)];
            }
            default:
            {
                // A hollow chestnut, and a tick of the clockwork after every word.
                Resonator shell = new();
                shell.Tune(410, 90);
                var wood = dry.Select(v => v + 0.10 * shell.Next(v)).ToArray();
                var peak = wood.Max(Math.Abs);
                for (var k = 0; manner.Ticks && k < score.Count - 1; k++)
                {
                    if (score[k].Part is not { Buzz: 0, Hiss: 0, Aspirated: 0 } || score[k].End - score[k].Begin < 0.08) continue;
                    var start = (int)((score[k].Begin + 0.035) * Sounds.Rate);
                    for (var i = 0; i < 1500 && start + i < wood.Length; i++)
                        wood[start + i] += 0.16 * peak * Math.Sin(2 * Math.PI * 2300 * i / Sounds.Rate) * Math.Exp(-i / 260.0) * Math.Min(1, i / 40.0);
                }
                return wood;
            }
        }
    }

    /// <summary>The files are mono with 16 bits, at <see cref="Sounds.Rate"/>, just like the ones from <see cref="Sounds.Wav(double[])"/>.</summary>
    private static double[] FromFile(Skin skin, int phrase)
    {
        var name = $"Voices/{skin.ToString().ToLowerInvariant()}-{phrase + 1}.wav";
        using var file = typeof(Babble).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var samples = new double[(bytes.Length - 44) / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(44 + 2 * i)) / (double)short.MaxValue;
        return samples;
    }

    /// <summary>How far his mouth would be open, from 0 to 1, so that he can move along.</summary>
    public static double[] Movement(double[] samples)
    {
        var size = Sounds.Rate / MovesPerSecond;
        var loud = samples.Chunk(size).Select(c => Math.Sqrt(c.Average(v => v * v))).ToArray();
        var most = loud.Max();
        return [.. loud.Select(v => v / most)];
    }

    /// <summary>It is for fun, so it is not among the alerts.</summary>
    public static bool MayTalk(Speech speech, SoundLevel level) => speech != Speech.Off && level == SoundLevel.All;

    /// <summary>Another phrase than the last one.</summary>
    public static int Next(Speech speech, int? last, Random random)
    {
        var count = Phrases(speech);
        // After a change of voice, the last phrase can be one that this voice does not have.
        return last < count ? (last.Value + random.Next(1, count)) % count : random.Next(count);
    }

    private readonly record struct Moment(double Begin, double End, Part Part, double From, double To);

    /// <summary>The parts of a phrase, one after another in time.</summary>
    private static List<Moment> Score(Syllable[] words, Voice voice)
    {
        var score = new List<Moment>();
        var t = 0.0;
        foreach (var syllable in words)
        {
            var parts = syllable.Sounds.SelectMany(c => Letters[c]).Select(p => p with { Seconds = p.Seconds * voice.Pace * (p.Vowel ? syllable.Length : 1) }).ToArray();
            var (total, done) = (parts.Sum(p => p.Seconds), 0.0);
            foreach (var part in parts)
            {
                double Pitch(double x) => syllable.From + (syllable.To - syllable.From) * x / total;
                score.Add(new(t + done, t + done + part.Seconds, part, Pitch(done), Pitch(done + part.Seconds)));
                done += part.Seconds;
            }
            t += total;
            if (syllable.Rest <= 0) continue;
            // The mouth stays where it was.
            score.Add(new(t, t + syllable.Rest, parts[^1] with { Buzz = 0, Hiss = 0, Aspirated = 0 }, syllable.To, syllable.To));
            t += syllable.Rest;
        }
        return score;
    }

    /// <summary>A saw wave with its jump rounded off, so that it does not whistle.</summary>
    private static double Saw(double phase, double step)
    {
        var v = 2 * phase - 1;
        if (phase < step) { var x = phase / step; v -= x + x - x * x - 1; }
        else if (phase > 1 - step) { var x = (phase - 1) / step; v -= x * x + x + x + 1; }
        return v;
    }

    /// <summary>Follows a value without jumping.</summary>
    private sealed class Glide(double seconds, double start = 0)
    {
        private readonly double _share = 1 - Math.Exp(-1 / (seconds * Sounds.Rate));
        private double _first = start;

        public double Now { get; private set; } = start;

        public double To(double target)
        {
            _first += _share * (target - _first);
            return Now += _share * (_first - Now);
        }
    }

    /// <summary>Lets one pitch through better than the others.</summary>
    private sealed class Resonator
    {
        private double _a, _b, _c, _y1, _y2;

        public void Tune(double pitch, double width)
        {
            _c = -Math.Exp(-2 * Math.PI * width / Sounds.Rate);
            _b = 2 * Math.Exp(-Math.PI * width / Sounds.Rate) * Math.Cos(2 * Math.PI * pitch / Sounds.Rate);
            _a = 1 - _b - _c;
        }

        public double Next(double x)
        {
            var y = _a * x + _b * _y1 + _c * _y2;
            (_y2, _y1) = (_y1, y);
            return y;
        }
    }
}
