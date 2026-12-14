/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */

using System;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Demonstrates controlling and observing shared and per-agent media channels with PlayMedia, StopMedia, GetMediaState, SubscribeToMediaChanged, and indexed overrides.</summary>
/// <remarks>Chat commands on the default channel:
/// /play &lt;channel&gt; &lt;url&gt; — plays a looping URL for everyone on channels 1–4.
/// /stop &lt;channel&gt; — stops and clears the channel for everyone.
/// /state &lt;channel&gt; — logs the current shared state of the channel.
/// /myplay &lt;channel&gt; &lt;url&gt; — plays a URL starting at 10 s for the sender only.
/// /mystop &lt;channel&gt; — stops the channel for the sender only.
/// /override &lt;channel&gt; &lt;url&gt; — sets an indexed channel using the no-callback legacy overload.</remarks>
public class MediaPlayerExample : SceneObjectScript
{
    public override void Init()
    {
        ScenePrivate.SubscribeToMediaChanged(OnMediaChanged);
        ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);

        MediaChannelState ch1 = ScenePrivate.GetMediaState(1);
        Log.Write("Initial channel 1: hasUrl=" + !string.IsNullOrEmpty(ch1.Url) + " source=" + (ch1.Source.HasValue ? ch1.Source.Value.ToString() : "null") + " loop=" + ch1.Loop);
    }

    private void OnMediaChanged(MediaChangedData data)
    {
        Log.Write("MediaChanged ch=" + data.Channel
            + " hasUrl=" + !string.IsNullOrEmpty(data.Url)
            + " source=" + data.Source
            + " setBy=" + data.SetBy
            + " loop=" + data.Loop
            + " start=" + data.StartSeconds);
    }

    private void OnChat(ChatData data)
    {
        if (data == null || string.IsNullOrEmpty(data.Message))
        {
            return;
        }

        string[] tokens = data.Message.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2)
        {
            return;
        }

        int channel;
        if (!int.TryParse(tokens[1], out channel) || channel < 1 || channel > 4)
        {
            return;
        }

        string cmd = tokens[0].ToLowerInvariant();
        if (cmd == "/play" && tokens.Length >= 3)
        {
            MediaOptions options = new MediaOptions
            {
                Loop = true,
                StartSeconds = 0.0f,
                Width = 1280,
                Height = 720
            };
            ScenePrivate.PlayMedia(channel, tokens[2], options, (opc) =>
            {
                if (!opc.Success)
                {
                    Log.Write("Scene PlayMedia failed: " + opc.Message);
                }
            });
        }
        else if (cmd == "/stop")
        {
            ScenePrivate.StopMedia(channel);
        }
        else if (cmd == "/state")
        {
            MediaChannelState state = ScenePrivate.GetMediaState(channel);
            Log.Write("Channel " + channel
                + ": hasUrl=" + !string.IsNullOrEmpty(state.Url)
                + " loop=" + state.Loop
                + " start=" + state.StartSeconds
                + " elapsed=" + state.ElapsedSeconds
                + " source=" + (state.Source.HasValue ? state.Source.Value.ToString() : "null")
                + " setBy=" + state.SetBy);
        }
        else if (cmd == "/myplay" && tokens.Length >= 3)
        {
            AgentPrivate agent = ScenePrivate.FindAgent(data.SourceId);
            if (agent != null && agent.IsValid)
            {
                agent.PlayMedia(channel, tokens[2], new MediaOptions
                {
                    Loop = false,
                    StartSeconds = 10.0f
                });
            }
        }
        else if (cmd == "/mystop")
        {
            AgentPrivate agent = ScenePrivate.FindAgent(data.SourceId);
            if (agent != null && agent.IsValid)
            {
                agent.StopMedia(channel);
            }
        }
        else if (cmd == "/override" && tokens.Length >= 3)
        {
            ScenePrivate.OverrideIndexedMediaSource(tokens[2], channel);
        }
    }
}
