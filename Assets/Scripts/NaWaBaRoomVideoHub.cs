using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Unity.WebRTC;
using UnityEngine;

// The host's video for every web guest (NAWABA_SPEC_v9 A). One per multiplayer session: it sits
// on the DontDestroyOnLoad session root beside the RemoteInputGateway, so the guests' video keeps
// running through stage changes (V5).
// - The game view is captured once (letterboxed into the preset's size) into one VideoStreamTrack;
//   every guest ("viewer", at most 4) gets their own RTCPeerConnection with that same track and the
//   same encoding settings (V3, NaWaBaVideoQuality).
// - A guest gets video as soon as they join (viewer_joined), independent of control. Each attempt
//   has its own videoId; a failed attempt is retried after 2, 5 and 10 s, then only when the guest
//   presses "reconnect video" (video_retry). A watching guest's failure never touches control; the
//   player's is reported and the server returns control to the host (V6).
// - Capture and runInBackground run only while at least one guest is in the room.
// - Sound (NAWABA_SPEC_v9_Audio): one AudioStreamTrack beside the video track, in the same stream and
//   the same first offer of every guest's peer. NaWaBaAudioTap on the active AudioListener copies the
//   host's mix into it without changing what the host hears; when a scene load replaces the listener
//   the tap moves to the new one (same track, no renegotiation, silence while there is none). Opus
//   stereo, about 96 kbps (the guest's answer is asked for stereo, the sender is capped).
// - Every 10 s one log line: preset, guests, capture fps, audio, and per guest state / bitrate / encoder.
// Single player: does nothing.
[DisallowMultipleComponent]
public sealed class NaWaBaRoomVideoHub : MonoBehaviour
{
    private const int MaxViewers = 4;
    // A short "Disconnected" often recovers by itself; it fails after this long (the value the user
    // set for the per-stage sender, kept).
    private const double DisconnectGrace = 4;
    private const double SetupTimeout = 65;
    private static readonly double[] RetryDelays = { 2, 5, 10 };
    private const double PerfLogInterval = 10;
    private const ulong AudioMaxBitrate = 96000;
    private const double ListenerCheckInterval = 0.5;

    private sealed class Viewer
    {
        public string viewerId;
        public string videoId = "";
        public RTCPeerConnection peer;
        public RTCRtpSender sender;
        public RTCRtpSender audioSender;
        public Coroutine routine;
        public string answer;
        public string failure;          // set by callbacks / the negotiation; handled in Update
        public bool failedInBrowser;    // the browser reported it: nothing to report back
        public bool connected;
        public double startedAt, disconnectedAt, retryAt;
        public int failures;
        public bool waitingForButton;
        public string candidateSummary = "";
        public ulong statsBytes;
        public long statsAt;
        public string statsText = "";
        public ulong audioStatsBytes;
        public long audioStatsAt;
        public string audioStatsText = "";
    }

    private RemoteInputGateway gateway;
    private bool registered;
    private readonly Dictionary<string, Viewer> viewers = new Dictionary<string, Viewer>();

    // Shared capture.
    private NaWaBaVideoQuality.Preset preset;
    private RenderTexture screenTexture, videoTexture;
    private VideoStreamTrack track;
    private MediaStream stream;
    private AudioStreamTrack audioTrack;
    private AudioListener tappedListener;
    private double nextListenerCheckAt;
    private string audioLogText = "";
    private Coroutine captureRoutine, updateRoutine, startRoutine;
    private bool capturing, firstCapture, savedBackground, previousBackground;
    private int framesCaptured;
    private double fpsWindowAt, nextPerfLogAt;
    private float captureFps;
    private bool readingStats;

    public int ViewerCount => viewers.Count;

    public bool IsViewerConnected(string viewerId) =>
        !string.IsNullOrEmpty(viewerId) && viewers.TryGetValue(viewerId, out Viewer v) &&
        v.peer != null && v.connected;

    private static double Now => Time.realtimeSinceStartupAsDouble;

    private void OnEnable()
    {
        if (GameSession.Mode != GameMode.Multiplayer) { enabled = false; return; }
        gateway = GetComponent<RemoteInputGateway>();
        if (gateway == null || !gateway.RegisterVideoHub(this))
        {
            Debug.LogError("NaWaBaRoomVideoHub: needs the session's RemoteInputGateway on the same object.", this);
            enabled = false;
            return;
        }
        registered = true;
        gateway.ViewerJoined += OnViewerJoined;
        gateway.ViewerLeft += OnViewerLeft;
        gateway.VideoAnswerReceived += OnVideoAnswer;
        gateway.VideoReadyReceived += OnVideoReady;
        gateway.VideoFailedReceived += OnVideoFailed;
        gateway.VideoRetryRequested += OnVideoRetry;
        gateway.RoomReset += OnRoomReset;
    }

    private void OnDisable()
    {
        if (registered && gateway != null)
        {
            gateway.ViewerJoined -= OnViewerJoined;
            gateway.ViewerLeft -= OnViewerLeft;
            gateway.VideoAnswerReceived -= OnVideoAnswer;
            gateway.VideoReadyReceived -= OnVideoReady;
            gateway.VideoFailedReceived -= OnVideoFailed;
            gateway.VideoRetryRequested -= OnVideoRetry;
            gateway.RoomReset -= OnRoomReset;
            gateway.UnregisterVideoHub(this);
        }
        registered = false;
        OnRoomReset();
    }

    // ---------- gateway events ----------

    private void OnViewerJoined(string viewerId)
    {
        if (viewers.ContainsKey(viewerId)) return;
        if (viewers.Count >= MaxViewers)
        {
            Debug.LogWarning($"[NaWaBa Room Video] more than {MaxViewers} guests: no video for {Short(viewerId)}", this);
            return;
        }
        viewers[viewerId] = new Viewer { viewerId = viewerId, retryAt = Now };
        Debug.Log($"[NaWaBa Room Video] guest {Short(viewerId)} joined ({viewers.Count})", this);
        EnsureCapture();
    }

    private void OnViewerLeft(string viewerId)
    {
        if (!viewers.TryGetValue(viewerId, out Viewer v)) return;
        ClosePeer(v);
        viewers.Remove(viewerId);
        Debug.Log($"[NaWaBa Room Video] guest {Short(viewerId)} left ({viewers.Count})", this);
        if (viewers.Count == 0) StopCapture();
    }

    private void OnVideoAnswer(string viewerId, string videoId, string sdp)
    {
        if (viewers.TryGetValue(viewerId, out Viewer v) && v.videoId == videoId && v.answer == null) v.answer = sdp;
    }

    // First frame on the guest's screen: the attempt worked.
    private void OnVideoReady(string viewerId, string videoId)
    {
        if (!viewers.TryGetValue(viewerId, out Viewer v) || v.videoId != videoId) return;
        v.failures = 0;
        v.waitingForButton = false;
        Debug.Log($"[NaWaBa Room Video] guest {Short(viewerId)} is watching", this);
    }

    private void OnVideoFailed(string viewerId, string videoId)
    {
        if (!viewers.TryGetValue(viewerId, out Viewer v) || v.videoId != videoId || v.failure != null) return;
        v.failedInBrowser = true;
        v.failure = "Guest browser reported a video failure. " + v.candidateSummary;
    }

    // The guest pressed "reconnect video": a fresh attempt right away.
    private void OnVideoRetry(string viewerId)
    {
        if (!viewers.TryGetValue(viewerId, out Viewer v)) return;
        ClosePeer(v);
        v.failures = 0;
        v.waitingForButton = false;
        v.retryAt = Now;
    }

    // New room or disconnected: every guest is gone.
    private void OnRoomReset()
    {
        foreach (Viewer v in viewers.Values) ClosePeer(v);
        viewers.Clear();
        StopCapture();
        NaWaBaVideoQuality.UnlockForNewRoom();
    }

    // ---------- per guest ----------

    private void Update()
    {
        if (!registered || viewers.Count == 0) return;
        double now = Now;
        foreach (Viewer v in viewers.Values)
        {
            if (v.failure != null) { Fail(v); continue; }
            if (v.peer == null && v.routine == null && !v.waitingForButton && now >= v.retryAt && track != null)
                StartAttempt(v);
            if (v.peer != null && !v.connected && now - v.startedAt > SetupTimeout)
                v.failure = "Video setup timed out. " + v.candidateSummary;
            if (v.disconnectedAt > 0 && v.failure == null && now - v.disconnectedAt > DisconnectGrace)
            {
                v.disconnectedAt = 0;
                v.failure = $"Video connection Disconnected for {DisconnectGrace:0} s. " + v.candidateSummary;
            }
        }
        UpdateAudioListener(now);
        UpdatePerfLog(now);
    }

    private void StartAttempt(Viewer v)
    {
        v.videoId = Guid.NewGuid().ToString("D");
        v.answer = null;
        v.failure = null;
        v.failedInBrowser = false;
        v.connected = false;
        v.startedAt = Now;
        v.statsBytes = 0;
        v.statsAt = 0;
        v.audioStatsBytes = 0;
        v.audioStatsAt = 0;
        v.routine = StartCoroutine(Guarded(v, Negotiate(v, v.videoId)));
    }

    private void Fail(Viewer v)
    {
        string attempt = v.videoId;
        bool reportBack = !v.failedInBrowser;
        Debug.LogWarning($"[NaWaBa Room Video] guest {Short(v.viewerId)}: {v.failure}", this);
        ClosePeer(v);
        if (reportBack) gateway.ReportVideoFailure(v.viewerId, attempt);
        v.failures++;
        if (v.failures > RetryDelays.Length)
        {
            v.waitingForButton = true;   // the guest's page now shows "reconnect video"
            Debug.LogWarning($"[NaWaBa Room Video] guest {Short(v.viewerId)}: {RetryDelays.Length} retries failed; " +
                "waiting for the guest's reconnect button", this);
        }
        else v.retryAt = Now + RetryDelays[v.failures - 1];
    }

    // Fail closed on C# exceptions as well as WebRTC operation errors.
    private IEnumerator Guarded(Viewer v, IEnumerator routine)
    {
        while (true)
        {
            bool more = false;
            object current = null;
            try { more = routine.MoveNext(); if (more) current = routine.Current; }
            catch (Exception error) { if (v.failure == null) v.failure = error.Message; }
            if (!more) { v.routine = null; yield break; }
            yield return current;
        }
    }

    private IEnumerator Negotiate(Viewer v, string attempt)
    {
        var configuration = new RTCConfiguration { iceServers = BuildIceServers() };
        var peer = new RTCPeerConnection(ref configuration);
        v.peer = peer;
        peer.OnConnectionStateChange = state => {
            if (v.peer != peer) return;
            bool was = v.connected;
            v.connected = state == RTCPeerConnectionState.Connected;
            if (v.connected && !was) Debug.Log($"[NaWaBa Room Video] guest {Short(v.viewerId)}: connected", this);
            if ((state == RTCPeerConnectionState.Failed || state == RTCPeerConnectionState.Closed) && v.failure == null)
                v.failure = "Video connection " + state + " " + v.candidateSummary;
            // A short drop often recovers by itself; Update() fails it only after DisconnectGrace.
            v.disconnectedAt = state == RTCPeerConnectionState.Disconnected ? Now : 0;
        };
        v.sender = peer.AddTrack(track, stream);
        // Sound rides in the same first offer (A2). It must never cost the guest the picture.
        if (audioTrack != null)
        {
            try { v.audioSender = peer.AddTrack(audioTrack, stream); }
            catch (Exception error)
            {
                v.audioSender = null;
                Debug.LogWarning($"[NaWaBa Room Video] guest {Short(v.viewerId)}: no sound ({error.Message})", this);
            }
        }
        foreach (var transceiver in peer.GetTransceivers())
            transceiver.Direction = RTCRtpTransceiverDirection.SendOnly;
        var offer = peer.CreateOffer();
        yield return offer;
        if (offer.IsError) throw new InvalidOperationException(offer.Error.message);
        var description = offer.Desc;
        var local = peer.SetLocalDescription(ref description);
        yield return local;
        if (local.IsError) throw new InvalidOperationException(local.Error.message);
        // A blocked STUN server or extra network adapters (VPN, virtual machines) can make
        // gathering take 10 s or more: after 4 s send the offer with what was found so far.
        double gatherStart = Now;
        while (peer.GatheringState != RTCIceGatheringState.Complete)
        {
            double waited = Now - gatherStart;
            bool found = peer.LocalDescription.sdp != null && peer.LocalDescription.sdp.Contains("a=candidate");
            if (waited >= 4 && found) break;
            if (waited >= 15) throw new InvalidOperationException("ICE gathering found no candidates (network blocked?).");
            yield return null;
        }
        v.candidateSummary = SummarizeCandidates(peer.LocalDescription.sdp, Now - gatherStart,
            peer.GatheringState == RTCIceGatheringState.Complete);
        Debug.Log($"[NaWaBa Room Video] guest {Short(v.viewerId)}: {v.candidateSummary}", this);
        if (!gateway.SendVideoOffer(v.viewerId, attempt, peer.LocalDescription.sdp))
            throw new InvalidOperationException("Could not send the video offer.");
        while (v.answer == null) yield return null;
        description = new RTCSessionDescription { type = RTCSdpType.Answer, sdp = AskForStereoOpus(v.answer) };
        var remote = peer.SetRemoteDescription(ref description);
        yield return remote;
        if (remote.IsError) throw new InvalidOperationException(remote.Error.message);
        var parameters = v.sender.GetParameters();
        if (parameters.encodings == null || parameters.encodings.Length == 0)
            throw new InvalidOperationException("No video encoding parameters.");
        foreach (var encoding in parameters.encodings)
        {
            encoding.maxFramerate = (uint)preset.fps;
            encoding.maxBitrate = (ulong)preset.maxBitrate;
            encoding.scaleResolutionDownBy = 1;
        }
        var result = v.sender.SetParameters(parameters);
        if (result.errorType != RTCErrorType.None)
            throw new InvalidOperationException("Video settings failed: " + result.errorType);
        LimitAudio(v);
        v.connected = peer.ConnectionState == RTCPeerConnectionState.Connected;
    }

    private void ClosePeer(Viewer v)
    {
        if (v.routine != null) StopCoroutine(v.routine);
        v.routine = null;
        if (v.peer != null)
        {
            v.peer.OnConnectionStateChange = null;
            v.peer.Close();
            v.peer.Dispose();
            v.peer = null;
        }
        v.sender = null;
        v.audioSender = null;
        v.connected = false;
        v.disconnectedAt = 0;
        v.answer = null;
        v.failure = null;
        v.failedInBrowser = false;
        v.candidateSummary = "";
        v.statsText = "";
        v.audioStatsText = "";
    }

    // About 96 kbps of Opus per guest. A failure here only leaves the default rate.
    private void LimitAudio(Viewer v)
    {
        if (v.audioSender == null) return;
        try
        {
            var parameters = v.audioSender.GetParameters();
            if (parameters.encodings == null || parameters.encodings.Length == 0) return;
            foreach (var encoding in parameters.encodings) encoding.maxBitrate = AudioMaxBitrate;
            var result = v.audioSender.SetParameters(parameters);
            if (result.errorType != RTCErrorType.None)
                Debug.LogWarning($"[NaWaBa Room Video] guest {Short(v.viewerId)}: audio bitrate not set ({result.errorType})", this);
        }
        catch (Exception error)
        {
            Debug.LogWarning($"[NaWaBa Room Video] guest {Short(v.viewerId)}: audio bitrate not set ({error.Message})", this);
        }
    }

    // Browsers answer Opus as mono unless asked: add stereo=1 / sprop-stereo=1 and the 96 kbps
    // average to the guest's Opus format line before it is applied. No Opus line: unchanged.
    private static string AskForStereoOpus(string sdp)
    {
        if (string.IsNullOrEmpty(sdp)) return sdp;
        Match opus = Regex.Match(sdp, @"a=rtpmap:(\d+) opus/48000/2", RegexOptions.IgnoreCase);
        if (!opus.Success) return sdp;
        string pt = opus.Groups[1].Value;
        string extra = "stereo=1;sprop-stereo=1;maxaveragebitrate=" + AudioMaxBitrate;
        var fmtp = new Regex(@"a=fmtp:" + pt + @" ([^\r\n]*)");
        if (!fmtp.IsMatch(sdp))
            return sdp.Replace(opus.Value, opus.Value + "\r\na=fmtp:" + pt + " " + extra);
        return fmtp.Replace(sdp, match => {
            string value = Regex.Replace(match.Groups[1].Value,
                @"(^|;)\s*(stereo|sprop-stereo|maxaveragebitrate)=[^;]*", "").Trim(';', ' ');
            return "a=fmtp:" + pt + " " + (value.Length > 0 ? value + ";" : "") + extra;
        }, 1);
    }

    // ---------- shared capture ----------

    private void EnsureCapture()
    {
        if (capturing) return;
        capturing = true;
        preset = NaWaBaVideoQuality.LockForRoom();
        previousBackground = Application.runInBackground;
        savedBackground = true;
        Application.runInBackground = true;   // the guests keep watching when the host window loses focus
        Debug.Log($"[NaWaBa Room Video] room video {preset.id} ({preset.width}x{preset.height}, max {preset.fps} fps, " +
                  $"{preset.maxBitrate / 1000000f:0.#} Mbps per guest)", this);
        if (NaWaBaVideoQuality.WindowSmallerThan(preset))
            Debug.LogWarning($"[NaWaBa Room Video] the game window ({Screen.width}x{Screen.height}) is smaller than " +
                             $"{preset.height}p: the video is scaled up from it.", this);
        if (preset.fps > 30 && (Application.targetFrameRate > 0 && Application.targetFrameRate < preset.fps))
            Debug.LogWarning($"[NaWaBa Room Video] {preset.id}: the game is capped at {Application.targetFrameRate} fps, " +
                             $"so the video cannot reach {preset.fps} fps.", this);
        startRoutine = StartCoroutine(StartCapture());
    }

    private IEnumerator StartCapture()
    {
        // No native capture / WebRTC work in the same frame as the join (as in the earlier sender).
        yield return null;
        var format = WebRTC.GetSupportedRenderTextureFormat(SystemInfo.graphicsDeviceType);
        videoTexture = new RenderTexture(preset.width, preset.height, 0, format) { name = "NaWaBa Video " + preset.id };
        if (!videoTexture.Create())
        {
            Debug.LogError("[NaWaBa Room Video] could not create the video texture.", this);
            yield break;
        }
        firstCapture = false;
        framesCaptured = 0;
        fpsWindowAt = Now;
        nextPerfLogAt = Now + PerfLogInterval;
        captureRoutine = StartCoroutine(CaptureFrames());
        while (!firstCapture) yield return null;
        track = new VideoStreamTrack(videoTexture, Graphics.Blit);
        stream = new MediaStream();
        stream.AddTrack(track);
        CreateAudioTrack();
        yield return null;
        updateRoutine = StartCoroutine(WebRTC.Update());
        LogHostVideoInfo();
        startRoutine = null;
    }

    private IEnumerator CaptureFrames()
    {
        var endOfFrame = new WaitForEndOfFrame();
        while (true)
        {
            yield return endOfFrame;
            int width = Mathf.Max(2, Screen.width);
            int height = Mathf.Max(2, Screen.height);
            if (screenTexture == null || screenTexture.width != width || screenTexture.height != height)
            {
                if (screenTexture != null) Destroy(screenTexture);
                screenTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { name = "NaWaBa Game Capture" };
                if (!screenTexture.Create())
                {
                    Debug.LogError("[NaWaBa Room Video] could not create the screen texture.", this);
                    yield break;
                }
            }
            // The rendered Game view including Screen Space Overlay UI (not the Editor panels).
            ScreenCapture.CaptureScreenshotIntoRenderTexture(screenTexture);
            // Keep the aspect ratio with black bars when the host window is another shape.
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = videoTexture;
            GL.PushMatrix();
            try
            {
                GL.Clear(true, true, Color.black);
                GL.LoadPixelMatrix(0, preset.width, preset.height, 0);
                float scale = Mathf.Min((float)preset.width / width, (float)preset.height / height);
                float w = width * scale;
                float h = height * scale;
                Graphics.DrawTexture(new Rect((preset.width - w) * 0.5f, (preset.height - h) * 0.5f, w, h), screenTexture);
            }
            finally { GL.PopMatrix(); RenderTexture.active = previous; }
            firstCapture = true;
            framesCaptured++;
        }
    }

    // One sound track for every guest, fed by NaWaBaAudioTap. Without it the guests get the picture only.
    private void CreateAudioTrack()
    {
        try
        {
            audioTrack = new AudioStreamTrack();
            stream.AddTrack(audioTrack);
            NaWaBaAudioTap.SetTarget(audioTrack);
            nextListenerCheckAt = 0;
            UpdateAudioListener(Now);
        }
        catch (Exception error)
        {
            Debug.LogWarning("[NaWaBa Room Video] no sound for the guests: " + error.Message, this);
            NaWaBaAudioTap.SetTarget(null);
            if (audioTrack != null && stream != null) { try { stream.RemoveTrack(audioTrack); } catch (Exception) { } }
            audioTrack?.Dispose();
            audioTrack = null;
        }
    }

    // The listener lives on a scene camera, so a scene load replaces it (A3): move the tap to the
    // active listener; the track and the peers stay as they are. No listener (loading) = silence.
    private void UpdateAudioListener(double now)
    {
        if (audioTrack == null || now < nextListenerCheckAt) return;
        nextListenerCheckAt = now + ListenerCheckInterval;
        NaWaBaAudioTap tap = NaWaBaAudioTap.Current;
        if (tappedListener != null && tappedListener.isActiveAndEnabled && tap != null &&
            tap.gameObject == tappedListener.gameObject) return;
        AudioListener listener = null;
        foreach (AudioListener candidate in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            if (candidate.isActiveAndEnabled) { listener = candidate; break; }
        tappedListener = listener;
        if (listener == null) { NaWaBaAudioTap.MakeCurrent(null); return; }
        tap = listener.GetComponent<NaWaBaAudioTap>();
        if (tap == null) tap = listener.gameObject.AddComponent<NaWaBaAudioTap>();
        NaWaBaAudioTap.MakeCurrent(tap);
        Debug.Log($"[NaWaBa Room Video] guest sound from the AudioListener on '{listener.gameObject.name}' " +
                  $"({NaWaBaAudioTap.SampleRate} Hz)", this);
    }

    private void StopCapture()
    {
        if (!capturing) return;
        capturing = false;
        // Stop feeding before the track goes away (SetTarget waits for a running audio callback).
        NaWaBaAudioTap.SetTarget(null);
        NaWaBaAudioTap.MakeCurrent(null);
        tappedListener = null;
        if (stream != null && audioTrack != null) stream.RemoveTrack(audioTrack);
        audioTrack?.Dispose();
        audioTrack = null;
        if (startRoutine != null) StopCoroutine(startRoutine);
        if (captureRoutine != null) StopCoroutine(captureRoutine);
        if (updateRoutine != null) StopCoroutine(updateRoutine);
        startRoutine = captureRoutine = updateRoutine = null;
        if (stream != null && track != null) stream.RemoveTrack(track);
        track?.Dispose();
        track = null;
        stream?.Dispose();
        stream = null;
        if (screenTexture != null) Destroy(screenTexture);
        if (videoTexture != null) Destroy(videoTexture);
        screenTexture = null;
        videoTexture = null;
        firstCapture = false;
        if (savedBackground) Application.runInBackground = previousBackground;
        savedBackground = false;
        Debug.Log("[NaWaBa Room Video] no guests: capture stopped", this);
    }

    // ---------- diagnostics ----------

    private void UpdatePerfLog(double now)
    {
        if (!capturing || now < nextPerfLogAt || readingStats) return;
        double seconds = Math.Max(0.001, now - fpsWindowAt);
        captureFps = (float)(framesCaptured / seconds);
        framesCaptured = 0;
        audioLogText = DescribeAudio(NaWaBaAudioTap.TakeBlocksSent() / seconds);
        fpsWindowAt = now;
        nextPerfLogAt = now + PerfLogInterval;
        StartCoroutine(LogPerformance());
    }

    // "[NaWaBa Room Video] 720p30 · viewers 3 · fps 29.8 · 1a2b: Connected 2.71 Mbps NvEnc · ..."
    private IEnumerator LogPerformance()
    {
        readingStats = true;
        var list = new List<Viewer>(viewers.Values);
        foreach (Viewer v in list)
        {
            RTCPeerConnection peer = v.peer;
            if (peer == null || v.sender == null) { v.statsText = v.waitingForButton ? "waiting for reconnect" : "connecting"; continue; }
            var op = v.sender.GetStats();
            yield return op;
            if (v.peer != peer || op.IsError || op.Value == null) continue;
            foreach (RTCStats stats in op.Value.Stats.Values)
            {
                if (!(stats is RTCOutboundRTPStreamStats outbound)) continue;
                string rate = "";
                if (v.statsAt > 0 && stats.Timestamp > v.statsAt)
                    rate = $"{(outbound.bytesSent - v.statsBytes) * 8.0 / ((stats.Timestamp - v.statsAt) / 1e6) / 1e6:0.00} Mbps";
                v.statsBytes = outbound.bytesSent;
                v.statsAt = stats.Timestamp;
                v.statsText = $"{(v.connected ? "Connected" : "not connected")} {rate} {outbound.encoderImplementation} " +
                              $"{outbound.frameWidth}x{outbound.frameHeight} {outbound.framesPerSecond:0.#}fps".Trim();
            }
            op.Value.Dispose();
            yield return ReadAudioStats(v, peer);
        }
        var line = new StringBuilder($"[NaWaBa Room Video] {preset.id} · viewers {viewers.Count} · fps {captureFps:0.0}" +
                                     $" · audio {audioLogText}");
        foreach (Viewer v in list)
            line.Append($" · {Short(v.viewerId)}: {v.statsText}" +
                        (v.audioStatsText.Length > 0 ? ", audio " + v.audioStatsText : ""));
        Debug.Log(line.ToString(), this);
        if (preset.fps > 30 && captureFps < preset.fps - 5)
            Debug.LogWarning($"[NaWaBa Room Video] {preset.id}: the game runs at {captureFps:0} fps, below {preset.fps}; " +
                             "the video cannot be faster than the game (VSync / target frame rate).", this);
        readingStats = false;
    }

    // "on, Main Camera, 48000 Hz, 94 blocks/s" / "on, no listener (silent)" / "off".
    private string DescribeAudio(double blocksPerSecond)
    {
        if (audioTrack == null) return "off";
        string state;
        try { state = audioTrack.ReadyState == TrackState.Live ? "on" : audioTrack.ReadyState.ToString(); }
        catch (Exception) { state = "?"; }
        NaWaBaAudioTap tap = NaWaBaAudioTap.Current;
        if (tap == null) return state + ", no listener (silent)";
        return $"{state}, {tap.gameObject.name}, {NaWaBaAudioTap.SampleRate} Hz, {blocksPerSecond:0} blocks/s";
    }

    private IEnumerator ReadAudioStats(Viewer v, RTCPeerConnection peer)
    {
        RTCRtpSender audioSender = v.audioSender;
        if (audioSender == null || v.peer != peer) { v.audioStatsText = ""; yield break; }
        var op = audioSender.GetStats();
        yield return op;
        if (v.peer != peer || op.IsError || op.Value == null) yield break;
        foreach (RTCStats stats in op.Value.Stats.Values)
        {
            if (!(stats is RTCOutboundRTPStreamStats outbound)) continue;
            string rate = "measuring";
            if (v.audioStatsAt > 0 && stats.Timestamp > v.audioStatsAt)
                rate = $"{(outbound.bytesSent - v.audioStatsBytes) * 8.0 / ((stats.Timestamp - v.audioStatsAt) / 1e6) / 1e3:0} kbps";
            v.audioStatsBytes = outbound.bytesSent;
            v.audioStatsAt = stats.Timestamp;
            v.audioStatsText = rate;
        }
        op.Value.Dispose();
    }

    private static string Short(string id) => string.IsNullOrEmpty(id) || id.Length < 4 ? id : id.Substring(0, 4);

    // "ICE candidates host 2 / srflx 1 / relay 0 (3.1 s)". srflx 0 = this PC could not reach
    // any STUN server (UDP blocked by a VPN, security software or the network).
    private static string SummarizeCandidates(string sdp, double seconds, bool complete)
    {
        int host = Count(sdp, " typ host"), srflx = Count(sdp, " typ srflx"), relay = Count(sdp, " typ relay");
        string text = $"ICE candidates host {host} / srflx {srflx} / relay {relay} " +
            $"({seconds:0.0} s{(complete ? "" : ", gathering cut short")})";
        if (srflx == 0 && relay == 0)
            text += " - NO STUN RESULT: UDP looks blocked on this PC (VPN / firewall / security software). " +
                "Only players on the same local network can connect.";
        return text;
    }

    private static int Count(string text, string part)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int count = 0;
        for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    // Same STUN/TURN list as the browsers (from the server); Google STUN when none was sent.
    private RTCIceServer[] BuildIceServers()
    {
        var list = new List<RTCIceServer>();
        RemoteInputGateway.IceServer[] fromServer = gateway != null ? gateway.IceServers : null;
        if (fromServer != null)
        {
            foreach (RemoteInputGateway.IceServer server in fromServer)
            {
                if (server == null || server.urls == null || server.urls.Length == 0) continue;
                var ice = new RTCIceServer { urls = server.urls };
                if (!string.IsNullOrEmpty(server.username))
                {
                    ice.username = server.username;
                    ice.credential = server.credential;
                    ice.credentialType = RTCIceCredentialType.Password;
                }
                list.Add(ice);
            }
        }
        if (list.Count == 0) list.Add(new RTCIceServer { urls = new[] { "stun:stun.l.google.com:19302" } });
        return list.ToArray();
    }

    private static bool loggedVideoInfo;

    // Check on another PC: what this machine uses to capture and encode the video.
    private void LogHostVideoInfo()
    {
        if (loggedVideoInfo) return;
        loggedVideoInfo = true;
        bool relay = false;
        if (gateway != null && gateway.IceServers != null)
            foreach (RemoteInputGateway.IceServer server in gateway.IceServers)
                if (server?.urls != null)
                    foreach (string url in server.urls)
                        if (url != null && url.StartsWith("turn")) relay = true;
        Debug.Log("[NaWaBa Room Video] HOST INFO\n" +
            $"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceVendor}, {SystemInfo.graphicsMemorySize} MB)\n" +
            $"Graphics API: {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceVersion}\n" +
            $"Video texture: {(videoTexture != null ? videoTexture.format.ToString() : "?")} {preset.width}x{preset.height} ({preset.id})\n" +
            $"OS: {SystemInfo.operatingSystem} | CPU: {SystemInfo.processorType}\n" +
            $"ICE: {(relay ? "STUN + TURN relay" : "STUN only")}", this);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => loggedVideoInfo = false;
}
