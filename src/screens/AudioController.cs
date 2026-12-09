using Godot;
using House.Screens.Logic;

namespace House.Screens;

public partial class AudioController : Node
{
    private AudioStreamPlayer _music = null!;
    private AudioStreamPlayer _sfx = null!;
    private readonly Dictionary<string, AudioStream> _cache = new(StringComparer.OrdinalIgnoreCase);
    private PlayerSettings? _settings;

    public override void _Ready()
    {
        _music = new AudioStreamPlayer { Name = "MusicPlayer" };
        _sfx = new AudioStreamPlayer { Name = "SfxPlayer" };
        AddChild(_music);
        AddChild(_sfx);

        AudioStream? score = LoadStream("noir-score");
        if (score is AudioStreamWav wav)
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        if (score is not null)
        {
            _music.Stream = score;
            _music.Play();
        }
        ApplyVolume();
    }

    public void ApplySettings(PlayerSettings settings)
    {
        _settings = settings;
        ApplyVolume();
    }

    public void PlaySfx(string name)
    {
        if (_settings is { Muted: true } || _settings is { EffectsVolume: <= 0.001 })
            return;
        AudioStream? stream = LoadStream(name);
        if (stream is null)
            return;
        _sfx.Stream = stream;
        _sfx.Play();
    }

    public void StopPlayback()
    {
        _sfx.Stop();
        _music.Stop();
        _sfx.Stream = null;
        _music.Stream = null;
    }

    private void ApplyVolume()
    {
        bool muted = _settings?.Muted ?? false;
        double musicVol = muted ? 0.0 : (_settings?.MusicVolume ?? 0.25);
        double sfxVol = muted ? 0.0 : (_settings?.EffectsVolume ?? 0.65);
        if (_music is not null)
            _music.VolumeDb = musicVol <= 0.001 ? -80f : (float)Mathf.LinearToDb(musicVol);
        if (_sfx is not null)
            _sfx.VolumeDb = sfxVol <= 0.001 ? -80f : (float)Mathf.LinearToDb(sfxVol);
    }

    private AudioStream? LoadStream(string name)
    {
        if (_cache.TryGetValue(name, out AudioStream? cached))
            return cached;
        string path = $"res://assets/audio/reference/{name}.wav";
        if (!ResourceLoader.Exists(path))
            return null;
        AudioStream? loaded = ResourceLoader.Load<AudioStream>(path);
        if (loaded is not null)
            _cache[name] = loaded;
        return loaded;
    }
}
