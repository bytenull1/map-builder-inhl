using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MapBuilder;

internal sealed class PlaytestRadio : MonoBehaviour
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".ogg" };
    private string[] tracks = [];
    private readonly System.Random random = new();
    private EventReference stockEvent;
    private EventInstance stock;
    private Sound stream;
    private Channel channel;
    private float volume = 1f;
    private float volumeStep;
    private int track;
    private bool playing;
    private bool paused;
    private bool autoplay = true;
    private bool shuffle;
    private bool replay;
    private Space.PointLight autoplayLight = null!; // Assigned on the inactive clone.
    private Space.PointLight shuffleLight = null!;
    private Space.PointLight replayLight = null!;

    internal void Bind(EventReference playback, float step, Space.PointLight autoplayIndicator,
        Space.PointLight shuffleIndicator, Space.PointLight replayIndicator)
    {
        stockEvent = playback;
        volumeStep = step;
        autoplayLight = autoplayIndicator;
        shuffleLight = shuffleIndicator;
        replayLight = replayIndicator;
    }

    private void Start()
    {
        RefreshLights();
        try
        {
            tracks = Directory.EnumerateFiles(ResourceLoader.CustomMusicFolderPath)
                .Where(path => SupportedExtensions.Contains(Path.GetExtension(path)))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning($"Map Builder radio could not read CustomMusic: {error.Message}");
        }
    }

    internal Action? Control(string method) => method switch
    {
        nameof(Radio.TogglePlayPause) => TogglePlayback,
        nameof(Radio.Next) => () => SelectTrack(1),
        nameof(Radio.Prev) => () => SelectTrack(-1),
        nameof(Radio.VolumeUp) => () => SetVolume(volume + volumeStep),
        nameof(Radio.VolumeDown) => () => SetVolume(volume - volumeStep),
        nameof(Radio.ToggleAutoplay) => () => ToggleFlag(ref autoplay),
        nameof(Radio.ToggleShuffle) => () => ToggleFlag(ref shuffle),
        nameof(Radio.ToggleReplay) => () => ToggleFlag(ref replay),
        _ => null
    };

    private void ToggleFlag(ref bool flag)
    {
        flag = !flag;
        RefreshLights();
    }

    private void RefreshLights()
    {
        autoplayLight.Activated = autoplay;
        shuffleLight.Activated = shuffle;
        replayLight.Activated = replay;
    }

    private void TogglePlayback()
    {
        if (!playing)
        {
            Play();
            return;
        }
        paused = !paused;
        Pause(paused);
    }

    private void SelectTrack(int direction)
    {
        if (tracks.Length == 0)
        {
            MessagePopUp.Instance.Show("No tracks in CustomMusic.");
            return;
        }
        int step = direction > 0 && shuffle && tracks.Length > 1 ? random.Next(1, tracks.Length) : direction;
        track = (track + tracks.Length + step) % tracks.Length;
        Play();
    }

    private void Play()
    {
        paused = false;
        if (tracks.Length == 0)
        {
            if (stockEvent.IsNull) return;
            if (!stock.isValid()) stock = RuntimeManager.CreateInstance(stockEvent);
            stock.set3DAttributes(transform.To3DAttributes());
            stock.setVolume(volume);
            stock.setPaused(false);
            playing = stock.start() == RESULT.OK;
            return;
        }

        ReleaseStream();
        var system = RuntimeManager.CoreSystem;
        RESULT result = system.createSound(tracks[track], MODE.CREATESTREAM | MODE.LOOP_OFF | MODE._3D, out stream);
        if (result == RESULT.OK) result = system.playSound(stream, default, true, out channel);
        if (result != RESULT.OK)
        {
            Debug.LogWarning($"Map Builder radio could not play '{Path.GetFileName(tracks[track])}': {result}.");
            ReleaseStream();
            return;
        }
        channel.set3DMinMaxDistance(0.5f, 8f);
        UpdatePosition();
        channel.setVolume(volume);
        channel.setPaused(false);
        playing = true;
    }

    private void SetVolume(float value)
    {
        volume = Mathf.Clamp01(value);
        if (stock.isValid()) stock.setVolume(volume);
        if (channel.hasHandle()) channel.setVolume(volume);
    }

    private void Pause(bool value)
    {
        if (stock.isValid()) stock.setPaused(value);
        if (channel.hasHandle()) channel.setPaused(value);
    }

    private void UpdatePosition()
    {
        var attributes = transform.To3DAttributes();
        if (stock.isValid()) stock.set3DAttributes(attributes);
        if (channel.hasHandle()) channel.set3DAttributes(ref attributes.position, ref attributes.velocity);
    }

    private void Update()
    {
        if (!playing) return;
        UpdatePosition();
        if (paused) return;
        if (tracks.Length == 0)
        {
            if (stock.getPlaybackState(out var state) == RESULT.OK && state == PLAYBACK_STATE.STOPPED)
                playing = false;
        }
        else if (channel.isPlaying(out bool active) != RESULT.OK || !active)
        {
            ReleaseStream();
            if (autoplay)
            {
                if (replay) Play();
                else SelectTrack(1);
            }
        }
    }

    private void OnEnable() => Pause(paused);
    private void OnDisable() => Pause(true);

    private void OnDestroy()
    {
        ReleaseStream();
        if (!stock.isValid()) return;
        stock.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        stock.release();
    }

    private void ReleaseStream()
    {
        playing = false;
        if (channel.hasHandle()) channel.stop();
        if (stream.hasHandle()) stream.release();
        channel = default;
        stream = default;
    }
}
