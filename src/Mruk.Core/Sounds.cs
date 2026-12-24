using System.Buffers.Binary;

namespace Mruk.Core;

public enum Sound
{
    /// <summary>The question window goes out.</summary>
    LightsOut,
    /// <summary>He is clicked.</summary>
    Poke,
    /// <summary>He opens up by himself, because there is something to do.</summary>
    Wake,
    /// <summary>He looks out for a moment while nothing happens.</summary>
    Peek,
    /// <summary>The user is needed.</summary>
    Waiting,
    /// <summary>A run stopped with an error.</summary>
    Failed,
    /// <summary>A run is finished.</summary>
    Done,
}

/// <summary>Which sounds may be heard. Alerts are the ones that say something about Claude Code, or a reminder.</summary>
public enum SoundLevel { All, Alerts, Off }

/// <summary>
/// Every sound is calculated here, so there are no recordings. Each character has his own material:
/// wood and clockwork, glass and fire, linen and a music box, or square waves.
/// </summary>
public static class Sounds
{
    public const int Rate = 44100;

    public static bool IsAlert(Sound sound) => sound is Sound.Waiting or Sound.Failed or Sound.Done;

    public static bool MayPlay(Sound sound, SoundLevel level) => level == SoundLevel.All || (level == SoundLevel.Alerts && IsAlert(sound));

    /// <summary>The sound for a change of state, if it has one.</summary>
    public static Sound? For(Mood mood) => mood switch { Mood.Waiting => Sound.Waiting, Mood.Failed => Sound.Failed, Mood.Done => Sound.Done, _ => null };

    /// <summary>How loud each sound gets at most. The call for help is the loudest, and idle movements are the quietest.</summary>
    public static double Loudness(Sound sound) => sound switch
    {
        Sound.LightsOut => 0.26, Sound.Poke => 0.32, Sound.Wake => 0.18, Sound.Peek => 0.09,
        Sound.Waiting => 0.38, Sound.Failed => 0.32, _ => 0.16,
    };

    /// <summary>A name for the file. The question window sounds the same for everyone.</summary>
    public static string Name(Sound sound, Skin skin) => (sound == Sound.LightsOut ? "lights-out" : $"{skin}-{sound}").ToLowerInvariant();

    public static byte[] Wav(Sound sound, Skin skin) => Wav(Samples(sound, skin));

    /// <summary>A whole WAV file: mono, 16 bits.</summary>
    public static byte[] Wav(double[] samples)
    {
        var file = new byte[44 + samples.Length * 2];
        var s = file.AsSpan();
        "RIFF"u8.CopyTo(s);
        BinaryPrimitives.WriteInt32LittleEndian(s[4..], file.Length - 8);
        "WAVEfmt "u8.CopyTo(s[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(s[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(s[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], Rate);
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], Rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[34..], 16);
        "data"u8.CopyTo(s[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[40..], samples.Length * 2);
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(s[(44 + i * 2)..], (short)Math.Round(samples[i] * short.MaxValue));
        return file;
    }

    public static double[] Samples(Sound sound, Skin skin)
    {
        var tape = new Tape();
        // The times of Wake and Peek follow the movements: peeking opens at 0.3 s and shuts at 2.3 s.
        switch (sound, skin)
        {
            case (Sound.LightsOut, _):
                // A machine losing power: the hum sinks while its upper tones close, and the last point of light clicks out.
                tape.Hum(0, 0.46, from: 340, to: 70, gain: 1);
                tape.Breath(0, 0.40, from: 3200, to: 240, gain: 0.35);
                tape.Bell(0.40, 1240, 0.05, 0.30, 1, 2.4);
                break;

            // The alerts have the same tune for everyone, so that they are understood after changing the skin.
            case (Sound.Waiting, _):
                tape.Note(skin, 0, 880, 0.20);
                tape.Note(skin, 0.24, 1175, 0.34);
                break;
            case (Sound.Failed, _):
                tape.Note(skin, 0, 330, 0.17);
                tape.Note(skin, 0.20, 233, 0.32);
                break;
            case (Sound.Done, _):
                tape.Note(skin, 0, 784, 0.09);
                tape.Note(skin, 0.10, 988, 0.09);
                tape.Note(skin, 0.20, 1175, 0.22);
                break;

            case (Sound.Poke, Skin.Ognik):
                tape.Bell(0, 1180, 0.22, 1, 1, 2.76, 5.4);
                tape.Breath(0.05, 0.35, 500, 1500, 0.30);
                break;
            case (Sound.Wake, Skin.Ognik):
                tape.Breath(0, 0.60, 260, 1700, 1);
                tape.Bell(0.38, 880, 0.30, 0.45, 1, 2.76);
                tape.Bell(0.54, 1320, 0.35, 0.40, 1, 2.76);
                break;
            case (Sound.Peek, Skin.Ognik):
                tape.Breath(0.20, 0.35, 350, 1100, 0.8);
                tape.Bell(0.32, 1560, 0.18, 0.5, 1, 2.76);
                tape.Bell(2.20, 1040, 0.12, 0.8, 1, 2.76, 5.4);
                break;

            case (Sound.Poke, Skin.Zjawa):
                tape.Knock(0, 150, 0.07, 1);
                tape.Breath(0, 0.22, 1100, 420, 0.9);
                tape.Bell(0.10, 1568, 0.28, 0.40, 1, 3.0);
                tape.Bell(0.20, 1976, 0.32, 0.35, 1, 3.0);
                break;
            case (Sound.Wake, Skin.Zjawa):
                tape.Breath(0, 0.55, 500, 1300, 0.8);
                tape.Ticks(0.05, 7, 0.085, 0.085, 0.35);
                tape.Bell(0.30, 1175, 0.35, 0.6, 1, 3.0);
                tape.Bell(0.48, 1568, 0.35, 0.6, 1, 3.0);
                tape.Bell(0.72, 1976, 0.45, 0.6, 1, 3.0);
                break;
            case (Sound.Peek, Skin.Zjawa):
                tape.Breath(0.18, 0.40, 500, 1000, 0.8);
                tape.Bell(0.42, 1568, 0.30, 0.6, 1, 3.0);
                tape.Bell(2.10, 1175, 0.30, 0.5, 1, 3.0);
                tape.Breath(2.15, 0.35, 900, 400, 0.7);
                break;

            case (Sound.Poke, Skin.Piksel):
                tape.Blip(0, 660, 0.055, 1);
                tape.Blip(0.065, 990, 0.10, 1);
                break;
            case (Sound.Wake, Skin.Piksel):
                double[] rise = [330, 440, 554, 659, 880];
                for (var i = 0; i < rise.Length; i++) tape.Blip(0.08 + i * 0.11, rise[i], i == rise.Length - 1 ? 0.18 : 0.08, 1);
                break;
            case (Sound.Peek, Skin.Piksel):
                tape.Blip(0.28, 740, 0.05, 1);
                tape.Blip(0.36, 880, 0.07, 1);
                tape.Blip(2.20, 587, 0.09, 1);
                break;

            case (Sound.Poke, _):
                // A knuckle on polished wood, and the clockwork answers.
                tape.Knock(0, 410, 0.035, 1);
                tape.Knock(0, 1070, 0.018, 0.5);
                tape.Ticks(0.09, 4, 0.055, 0.038, 0.55);
                break;
            case (Sound.Wake, _):
                tape.Knock(0.04, 240, 0.05, 0.9);
                tape.Ticks(0.12, 13, 0.095, 0.040, 0.7);
                tape.Knock(0.92, 520, 0.05, 0.8);
                break;
            default:
                tape.Ticks(0.20, 4, 0.085, 0.085, 0.8);
                tape.Knock(2.20, 300, 0.04, 1);
                tape.Knock(2.20, 780, 0.02, 0.4);
                break;
        }
        return tape.Finish(Loudness(sound));
    }

    /// <summary>Adds up simple sounds. The noise is the same every time, so a sound never changes.</summary>
    private sealed class Tape
    {
        private readonly List<double> _data = [];
        private readonly Random _noise = new(7);

        private void Add(double start, double seconds, Func<double, double> wave)
        {
            var (first, count) = ((int)(start * Rate), (int)(seconds * Rate));
            while (_data.Count < first + count) _data.Add(0);
            // Nothing starts or stops with a click of its own.
            for (var i = 0; i < count; i++)
                _data[first + i] += wave(i / (double)Rate) * Math.Min(1, Math.Min(i / 40.0, (count - i) / 200.0));
        }

        private static double Sine(double cycles) => Math.Sin(2 * Math.PI * cycles);

        /// <summary>Struck glass or metal. Higher partials are weaker and fade sooner.</summary>
        public void Bell(double start, double pitch, double decay, double gain, params double[] partials) =>
            Add(start, decay * 5, t => gain * partials.Sum(p => Sine(pitch * p * t) * Math.Exp(-t / decay * p) / p));

        /// <summary>One note of a tune, made of what the character is made of.</summary>
        /// <param name="seconds">Only square waves stop by themselves. The others ring.</param>
        public void Note(Skin skin, double start, double pitch, double seconds)
        {
            switch (skin)
            {
                case Skin.Ognik: Bell(start, pitch, 0.32, 1, 1, 2.76, 5.4); break;
                case Skin.Zjawa: Bell(start, pitch, 0.26, 1, 1, 3); Ticks(start, 1, 0, 0, 0.15); break;
                case Skin.Piksel: Blip(start, pitch, seconds, 1); break;
                // A wooden bar, struck with a small mallet.
                default: Bell(start, pitch, 0.15, 1, 1, 3.9); Knock(start, pitch / 2, 0.02, 0.5); break;
            }
        }

        /// <summary>Struck wood or cloth: short, and its pitch drops at once.</summary>
        public void Knock(double start, double pitch, double decay, double gain) =>
            Add(start, decay * 6, t => gain * Sine(pitch * (t + 0.004 * (1 - Math.Exp(-t / 0.008)))) * Math.Exp(-t / decay));

        /// <summary>Clockwork. The gap between ticks goes from <paramref name="slow"/> to <paramref name="fast"/>.</summary>
        public void Ticks(double start, int count, double slow, double fast, double gain)
        {
            for (var i = 0; i < count; i++)
            {
                Bell(start, i % 2 == 0 ? 2300 : 2750, 0.006, gain, 1, 1.52);
                Knock(start, 900, 0.004, gain * 0.7);
                start += slow + (fast - slow) * i / Math.Max(1, count - 1);
            }
        }

        /// <summary>A square wave without the harmonics that would sound harsh.</summary>
        public void Blip(double start, double pitch, double seconds, double gain) =>
            Add(start, seconds, t => gain * (Sine(pitch * t) + Sine(3 * pitch * t) / 3 + Sine(5 * pitch * t) / 5 + Sine(7 * pitch * t) / 9) * (1 - 0.6 * t / seconds));

        /// <summary>Moving air: noise around one pitch that slides.</summary>
        public void Breath(double start, double seconds, double from, double to, double gain)
        {
            double low = 0, band = 0;
            Add(start, seconds, t =>
            {
                var f = 2 * Math.Sin(Math.PI * from * Math.Pow(to / from, t / seconds) / Rate);
                low += f * band;
                band += f * (_noise.NextDouble() * 2 - 1 - low - 0.7 * band);
                var swell = Math.Sin(Math.PI * Math.Pow(t / seconds, 0.6));
                return gain * 1.6 * band * swell;
            });
        }

        /// <summary>Two motors slightly out of tune, slowing down.</summary>
        public void Hum(double start, double seconds, double from, double to, double gain)
        {
            double a = 0, b = 0;
            Add(start, seconds, t =>
            {
                var x = t / seconds;
                var pitch = from * Math.Pow(to / from, x * x * (3 - 2 * x));
                a += pitch / Rate;
                b += pitch * 1.013 / Rate;
                var sum = 0.0;
                for (var n = 1; n <= 9; n++) sum += (Sine(n * a) + Sine(n * b)) / n * Math.Exp(-n * (0.15 + 0.9 * x));
                return gain * sum * Math.Pow(1 - x, 0.7) * (1 + 0.25 * Sine(23 * t));
            });
        }

        public double[] Finish(double loudness)
        {
            var peak = _data.Max(Math.Abs);
            return [.. _data.Select(v => v / peak * loudness)];
        }
    }
}
