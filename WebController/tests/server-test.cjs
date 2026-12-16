"use strict";
// Server tests for protocol 11 (NAWABA_SPEC_v9 section 5 + NAWABA_SPEC_GameMultiplayer_v2 steps 1 and 3).
// Run: node tests/server-test.cjs
// Each test starts its own server on a free local port with short timeouts.

const assert = require("node:assert/strict");
const { randomUUID, randomBytes } = require("node:crypto");
const WebSocket = require("ws");
const { createApplication } = require("../server.cjs");

const PROTOCOL = 11;
const SDP = "v=0\r\no=- 1 2 IN IP4 127.0.0.1\r\ns=-\r\nt=0 0\r\nm=video 9 UDP/TLS/RTP/SAVPF 96\r\n";
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

// ---------- harness ----------

class Client {
    constructor(socket) {
        this.socket = socket;
        this.messages = [];
        this.waiters = [];
        this.closed = null;
        this.roomId = "";
        socket.on("message", data => {
            const message = JSON.parse(data.toString());
            this.messages.push(message);
            for (const waiter of [...this.waiters]) waiter();
        });
        socket.on("close", (code, reason) => {
            this.closed = { code, reason: reason.toString() };
            for (const waiter of [...this.waiters]) waiter();
        });
    }
    send(type, extra = {}) {
        this.socket.send(JSON.stringify({ ...extra, type, protocolVersion: PROTOCOL, roomId: this.roomId }));
    }
    // The next message of this type (matching the filter) not seen before; consumes it.
    next(type, filter = () => true, timeout = 2000) {
        return new Promise((resolve, reject) => {
            const check = () => {
                const index = this.messages.findIndex(m => m.type === type && filter(m));
                if (index >= 0) {
                    const [message] = this.messages.splice(index, 1);
                    done();
                    resolve(message);
                    return true;
                }
                return false;
            };
            const done = () => {
                clearTimeout(timer);
                this.waiters = this.waiters.filter(w => w !== check);
            };
            const timer = setTimeout(() => { done(); reject(new Error(`timeout waiting for ${type}`)); }, timeout);
            if (!check()) this.waiters.push(check);
        });
    }
    // Asserts no message of this type arrives within ms.
    async none(type, ms = 300, filter = () => true) {
        await sleep(ms);
        const found = this.messages.find(m => m.type === type && filter(m));
        assert.equal(found, undefined, `unexpected ${type}: ${JSON.stringify(found)}`);
    }
    drop(type) { this.messages = this.messages.filter(m => m.type !== type); }
    waitClosed(timeout = 2000) {
        return new Promise((resolve, reject) => {
            if (this.closed) { resolve(this.closed); return; }
            const check = () => { if (this.closed) { done(); resolve(this.closed); } };
            const done = () => { clearTimeout(timer); this.waiters = this.waiters.filter(w => w !== check); };
            const timer = setTimeout(() => { done(); reject(new Error("socket not closed")); }, timeout);
            this.waiters.push(check);
        });
    }
    close() { try { this.socket.close(); } catch { } }
}

async function startServer(options = {}) {
    const hostKey = randomBytes(32).toString("hex");
    const app = createApplication({ hostKey, log: () => { }, startDelay: 100, readyTimeout: 5000,
        inputTimeout: 1000, videoTimeout: 600, offerTimeout: 600, handoverTimeout: 300, retryInterval: 5000,
        transitionTimeout: 5000, ...options });
    await new Promise(resolve => app.server.listen(0, "127.0.0.1", resolve));
    const port = app.server.address().port;
    const clients = [];
    const open = (url, headers) => new Promise((resolve, reject) => {
        const socket = new WebSocket(url, { headers });
        const client = new Client(socket);
        clients.push(client);
        socket.once("open", () => resolve(client));
        socket.once("error", reject);
    });
    const env = {
        app, port, hostKey, open,
        async host(playtest = false) {
            const host = await open(`ws://127.0.0.1:${port}/${playtest ? "playtest-host" : "host"}`, {
                ...(playtest ? {} : { "x-nawaba-host-key": hostKey }),
                "x-nawaba-protocol": String(PROTOCOL), "x-nawaba-guest-status": "1" });
            const hello = await host.next("host_hello");
            host.roomId = hello.roomId;
            host.joinKey = new URLSearchParams(hello.inviteUrl.split("#")[1]).get("join");
            host.code = (await host.next("room_code")).code;
            return host;
        },
        // A game player on /player. Joined: playerId set (and the host's player_joined consumed).
        // Refused: failedWith = join_failed reason.
        async player(host, { code = host && host.code, nickname = "Player", gameBuild = "10-0.1",
            protocolVersion = PROTOCOL } = {}) {
            const player = await open(`ws://127.0.0.1:${port}/player`);
            player.socket.send(JSON.stringify({ type: "player_hello", protocolVersion, roomCode: code, nickname, gameBuild }));
            const answer = await Promise.race([player.next("player_welcome"), player.next("join_failed")]);
            if (answer.type === "join_failed") {
                player.failedWith = answer.reason;
                await player.waitClosed();
                return player;
            }
            player.roomId = answer.roomId;
            player.playerId = answer.playerId;
            if (host) await host.next("player_joined", m => m.playerId === answer.playerId);
            return player;
        },
        // A guest that joined (controller_hello received); its viewerId comes from the host side.
        async guest(host) {
            const guest = await open(`ws://127.0.0.1:${port}/controller`, { origin: `http://127.0.0.1:${port}` });
            guest.roomId = host.roomId;
            guest.send("join", { joinKey: host.joinKey });
            const hello = await Promise.race([guest.next("controller_hello"), guest.waitClosed().then(c => ({ closedWith: c }))]);
            if (hello.closedWith) { guest.rejectedWith = hello.closedWith; return guest; }
            guest.controllerId = hello.controllerId;
            guest.viewerId = (await host.next("viewer_joined")).viewerId;
            return guest;
        },
        // Full video setup: offer -> answer -> ready. The guest then keeps its video alive.
        async watch(host, guest) {
            const videoId = randomUUID();
            host.send("video_offer", { viewerId: guest.viewerId, videoId, sdp: SDP });
            const offer = await guest.next("video_offer");
            assert.equal(offer.videoId, videoId);
            guest.send("video_answer", { videoId, sdp: SDP });
            await host.next("video_answer", m => m.viewerId === guest.viewerId);
            guest.send("video_ready", { videoId });
            await host.next("video_ready", m => m.viewerId === guest.viewerId);
            guest.videoId = videoId;
            guest.keepAlive(true);
            return videoId;
        },
        // Request -> (offered to the host runner) -> host approves -> play_ready -> playing.
        async play(host, guest, nickname = "Guest") {
            const entry = await env.request(guest, nickname);
            await host.next("request_offered", m => m.targetRequestId === entry.requestId);
            host.send("approve_control", { controllerId: entry.controllerId, requestId: entry.requestId });
            return env.start(host, guest);
        },
        async request(guest, nickname = "Guest") {
            guest.send("request_control", { nickname });
            const entry = await guest.next("request_received");
            guest.entry = entry;
            return entry;
        },
        // After control_granted: play_ready -> countdown -> control_started, then keep sending input.
        async start(host, guest) {
            const granted = await guest.next("control_granted");
            const forHost = await host.next("control_granted", m => m.grantId === granted.grantId);
            assert.equal(forHost.viewerId, guest.viewerId);
            guest.grant = { controllerId: granted.controllerId, requestId: granted.requestId, grantId: granted.grantId };
            guest.send("play_ready", guest.grant);
            await guest.next("countdown_started");
            await guest.next("control_started");
            guest.keepInput(true);
            return guest.grant;
        },
        async close() {
            for (const client of clients) { client.keepAlive?.(false); client.keepInput?.(false); client.close(); }
            await new Promise(resolve => app.server.close(resolve));
            for (const socket of app.wss.clients) socket.terminate();
        }
    };
    // Guest helpers that need timers.
    const proto = Client.prototype;
    proto.keepAlive = function (on) {
        clearInterval(this.aliveTimer);
        if (on) this.aliveTimer = setInterval(() => {
            if (this.socket.readyState === WebSocket.OPEN) this.send("video_alive", { videoId: this.videoId });
        }, 150);
    };
    proto.keepInput = function (on) {
        clearInterval(this.inputTimer);
        this.sequence = this.sequence || 0;
        if (on) this.inputTimer = setInterval(() => {
            if (this.socket.readyState === WebSocket.OPEN && this.grant)
                this.send("input", { ...this.grant, sequence: ++this.sequence, x: 0, y: 0, jump: 0, look: 0, lookY: 0 });
        }, 100);
    };
    return env;
}

const tests = [];
const test = (name, body, options) => tests.push({ name, body, options });

// ---------- A. watchers' video ----------

test("1 fifth guest is refused (Room full)", async env => {
    const host = await env.host();
    for (let i = 0; i < 4; i++) assert.ok(!(await env.guest(host)).rejectedWith);
    const fifth = await env.guest(host);
    assert.equal(fifth.rejectedWith.reason, "Room full");
});

test("2 host gets viewer_joined with a viewerId that is not the controllerId", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    assert.match(guest.viewerId, /^[0-9a-f-]{36}$/);
    assert.notEqual(guest.viewerId, guest.controllerId);
});

test("3 video_offer reaches only its viewer", async env => {
    const host = await env.host();
    const a = await env.guest(host);
    const b = await env.guest(host);
    host.send("video_offer", { viewerId: a.viewerId, videoId: randomUUID(), sdp: SDP });
    await a.next("video_offer");
    await b.none("video_offer");
});

test("4 video_answer reaches the host with the viewerId; another guest's videoId is ignored", async env => {
    const host = await env.host();
    const a = await env.guest(host);
    const b = await env.guest(host);
    const videoA = randomUUID(), videoB = randomUUID();
    host.send("video_offer", { viewerId: a.viewerId, videoId: videoA, sdp: SDP });
    host.send("video_offer", { viewerId: b.viewerId, videoId: videoB, sdp: SDP });
    await a.next("video_offer");
    await b.next("video_offer");
    b.send("video_answer", { videoId: videoA, sdp: SDP });   // not B's attempt
    await host.none("video_answer");
    a.send("video_answer", { videoId: videoA, sdp: SDP });
    const answer = await host.next("video_answer");
    assert.equal(answer.viewerId, a.viewerId);
    assert.equal(answer.videoId, videoA);
});

test("5 a new videoId makes the old attempt's answer/ready stale", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    const first = randomUUID(), second = randomUUID();
    host.send("video_offer", { viewerId: guest.viewerId, videoId: first, sdp: SDP });
    await guest.next("video_offer");
    host.send("video_offer", { viewerId: guest.viewerId, videoId: second, sdp: SDP });
    await guest.next("video_offer");
    guest.send("video_answer", { videoId: first, sdp: SDP });
    guest.send("video_ready", { videoId: first });
    await host.none("video_answer");
    await host.none("video_ready", 0);
    guest.send("video_answer", { videoId: second, sdp: SDP });
    await host.next("video_answer", m => m.videoId === second);
});

test("6 request before the video plays -> video_not_ready", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    guest.send("request_control", { nickname: "A" });
    const rejected = await guest.next("request_rejected");
    assert.equal(rejected.reason, "video_not_ready");
});

test("7 approved guest starts without another video_offer", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.play(host, guest);
    await guest.none("video_offer", 100);
    const started = await host.next("control_started");
    assert.equal(started.grantId, guest.grant.grantId);
});

test("8 player's video_failed revokes; a watcher's only reaches the host", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const player = await env.guest(host);
    const watcher = await env.guest(host);
    await env.watch(host, player);
    await env.watch(host, watcher);
    await env.play(host, player);
    watcher.send("video_failed", { videoId: watcher.videoId, reason: "test" });
    const failed = await host.next("video_failed");
    assert.equal(failed.viewerId, watcher.viewerId);
    await player.none("control_revoked", 200);
    player.keepAlive(false);
    player.send("video_failed", { videoId: player.videoId, reason: "test" });
    const revoked = await player.next("control_revoked");
    assert.equal(revoked.reason, "video_failed");
});

test("9 player's frozen video -> video_timeout; a watcher's does not matter", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const player = await env.guest(host);
    const watcher = await env.guest(host);
    await env.watch(host, player);
    await env.watch(host, watcher);
    await env.play(host, player);
    watcher.keepAlive(false);
    await player.none("control_revoked", 900);
    player.keepAlive(false);
    const revoked = await player.next("control_revoked");
    assert.equal(revoked.reason, "video_timeout");
});

test("10 stage change: resume without renegotiation, play_ready -> countdown", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    const grant = await env.play(host, guest);
    host.send("stage_transition", grant);
    await guest.next("stage_transition");
    guest.keepInput(false);
    host.send("resume_control", { controllerId: grant.controllerId, requestId: grant.requestId });
    const granted = await guest.next("control_granted", m => m.resumed === true);
    assert.notEqual(granted.grantId, grant.grantId);
    guest.grant = { controllerId: granted.controllerId, requestId: granted.requestId, grantId: granted.grantId };
    guest.send("play_ready", guest.grant);
    await guest.next("countdown_started");
    await guest.next("control_started");
    await guest.none("video_offer", 0);
});

test("11 a leaving guest -> viewer_left", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    guest.close();
    const left = await host.next("viewer_left");
    assert.equal(left.viewerId, guest.viewerId);
});

test("12 video_retry twice within 5 s reaches the host once", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    guest.send("video_retry");
    guest.send("video_retry");
    await host.next("video_retry");
    await host.none("video_retry");
});

test("13 malformed video messages close the socket", async env => {
    const host = await env.host();
    const a = await env.guest(host);
    a.send("video_answer", { videoId: "not-a-uuid", sdp: SDP });
    assert.equal((await a.waitClosed()).code, 1008);
    const b = await env.guest(host);
    const videoId = randomUUID();
    host.send("video_offer", { viewerId: b.viewerId, videoId, sdp: SDP });
    await b.next("video_offer");
    b.send("video_answer", { videoId, sdp: "hello" });
    assert.equal((await b.waitClosed()).code, 1008);
    const c = await env.guest(host);
    c.send("video_failed", { videoId: randomUUID(), reason: "x".repeat(101) });
    await c.none("x", 100);   // stale videoId: ignored before the length check
    const videoC = randomUUID();
    host.send("video_offer", { viewerId: c.viewerId, videoId: videoC, sdp: SDP });
    await c.next("video_offer");
    c.send("video_failed", { videoId: videoC, reason: "x".repeat(101) });
    assert.equal((await c.waitClosed()).code, 1008);
    host.send("video_offer", { viewerId: randomUUID(), videoId: "bad", sdp: SDP });
    assert.equal((await host.waitClosed()).code, 1008);
});

test("14 play_ready without a playing video starts no countdown", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    const entry = await env.request(guest);
    await host.next("request_offered");
    host.send("approve_control", { controllerId: entry.controllerId, requestId: entry.requestId });
    const granted = await guest.next("control_granted");
    // The video breaks (a new attempt is offered, not yet answered) before the page is ready.
    host.send("video_offer", { viewerId: guest.viewerId, videoId: randomUUID(), sdp: SDP });
    await guest.next("video_offer");
    guest.send("play_ready", { controllerId: granted.controllerId, requestId: granted.requestId, grantId: granted.grantId });
    await guest.none("countdown_started");
});

// ---------- B. runner approval ----------

test("15 no offer before approval_state(true)", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.request(guest);
    await host.none("request_offered");
});

test("16 approval_state(true): host and requester are offered", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    await env.watch(host, guest);
    const entry = await env.request(guest);
    host.send("approval_state", { allowed: true });
    const toHost = await host.next("request_offered");
    assert.equal(toHost.targetRequestId, entry.requestId);
    assert.equal(toHost.nickname, "Guest");
    assert.ok(toHost.expiresInMs > 0);
    const toGuest = await guest.next("request_offered");
    assert.equal(toGuest.requestId, entry.requestId);
    assert.equal(toGuest.toHost, true);
});

test("17 host runner approves in time -> grant", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.play(host, guest);
    const cleared = host.messages.find(m => m.type === "offer_cleared");
    assert.equal(cleared?.reason, "approved");
});

test("18 not approved in time -> expired and removed", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.request(guest);
    await host.next("request_offered");
    const rejected = await guest.next("request_rejected", () => true, 1500);
    assert.equal(rejected.reason, "request_expired");
    assert.equal((await host.next("offer_cleared")).reason, "expired");
    const queue = await host.next("queue_status", m => m.queue.length === 0);
    assert.equal(queue.queue.length, 0);
});

test("19 after expiry the same guest can request again (at the back)", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    await env.request(a, "A");
    await env.request(b, "B");
    await a.next("request_rejected", m => m.reason === "request_expired", 1500);
    const again = await env.request(a, "A");
    const queue = await host.next("queue_status", m => m.queue.length === 2 && m.queue[1].requestId === again.requestId, 1500);
    assert.equal(queue.queue[0].nickname, "B");
});

test("20 a queued guest's second request is ignored", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.request(guest);
    guest.send("request_control", { nickname: "Again" });
    await guest.none("request_received");
    await guest.none("request_rejected", 0);
});

test("21 two waiting: the second gets a fresh offer after the first expires", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    const first = await env.request(a, "A");
    const second = await env.request(b, "B");
    const offerA = await host.next("request_offered", m => m.targetRequestId === first.requestId);
    const offerB = await host.next("request_offered", m => m.targetRequestId === second.requestId, 1500);
    assert.equal(offerB.expiresInMs, offerA.expiresInMs);
    await b.next("request_offered");
});

test("22 web runner A is offered B's request, the host is not", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    await env.play(host, a, "A");
    host.drop("request_offered");
    const entry = await env.request(b, "B");
    const toA = await a.next("request_offered", m => m.targetRequestId === entry.requestId);
    assert.equal(toA.nickname, "B");
    const toB = await b.next("request_offered");
    assert.equal(toB.toHost, false);
    await host.none("request_offered", 100);
});

test("23 A approves -> runner_approved -> host approves -> handed over to B", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    await env.play(host, a, "A");
    const entry = await env.request(b, "B");
    await a.next("request_offered", m => m.targetRequestId === entry.requestId);
    a.send("approve_request", { ...a.grant, targetRequestId: entry.requestId });
    assert.equal((await a.next("offer_cleared")).reason, "approved");
    const approved = await host.next("runner_approved");
    assert.equal(approved.requestId, entry.requestId);
    host.send("approve_control", { controllerId: approved.controllerId, requestId: approved.requestId });
    const revoked = await a.next("control_revoked");
    assert.equal(revoked.reason, "handed_over");
    a.keepInput(false);
    await env.start(host, b);
});

test("24 approve_request from anyone but the runner, or with wrong ids, is ignored", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    const c = await env.guest(host);
    for (const guest of [a, b, c]) await env.watch(host, guest);
    await env.play(host, a, "A");
    const entry = await env.request(b, "B");
    await a.next("request_offered");
    b.send("approve_request", { controllerId: b.controllerId, requestId: entry.requestId, grantId: a.grant.grantId, targetRequestId: entry.requestId });
    c.send("approve_request", { controllerId: c.controllerId, requestId: "", grantId: "", targetRequestId: entry.requestId });
    a.send("approve_request", { ...a.grant, grantId: randomUUID(), targetRequestId: entry.requestId });
    a.send("approve_request", { ...a.grant, targetRequestId: randomUUID() });
    await host.none("runner_approved");
});

test("25 host approving directly while A is the runner -> not_available", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    await env.play(host, a, "A");
    const entry = await env.request(b, "B");
    await a.next("request_offered");
    host.send("approve_control", { controllerId: entry.controllerId, requestId: entry.requestId });
    const rejected = await host.next("request_rejected");
    assert.equal(rejected.reason, "not_available");
    await a.none("control_revoked", 100);
});

test("26 runner_approved not carried out in time -> request stays and is offered again", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    await env.play(host, a, "A");
    const entry = await env.request(b, "B");
    await a.next("request_offered");
    a.send("approve_request", { ...a.grant, targetRequestId: entry.requestId });
    await host.next("runner_approved");
    const again = await a.next("request_offered", m => m.targetRequestId === entry.requestId, 1500);
    assert.ok(again);
    await b.none("request_rejected", 0);
});

test("27 approval_state(false) suspends the offer; true offers it again", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    const entry = await env.request(guest);
    await host.next("request_offered");
    host.send("approval_state", { allowed: false });
    assert.equal((await host.next("offer_cleared")).reason, "suspended");
    await sleep(700);   // longer than the offer time: still waiting, not expired
    await guest.none("request_rejected", 0);
    host.send("approval_state", { allowed: true });
    const again = await host.next("request_offered");
    assert.equal(again.targetRequestId, entry.requestId);
});

test("28 runner A leaves during an offer -> control to the host, offered to the host", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    await env.play(host, a, "A");
    host.drop("request_offered");
    const entry = await env.request(b, "B");
    await a.next("request_offered");
    a.keepAlive(false); a.keepInput(false);
    a.close();
    assert.equal((await host.next("control_revoked")).reason, "controller_disconnected");
    const toHost = await host.next("request_offered", m => m.targetRequestId === entry.requestId);
    assert.ok(toHost);
});

test("29 host Take Back during an offer -> offered to the host", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    const grant = await env.play(host, a, "A");
    host.drop("request_offered");
    const entry = await env.request(b, "B");
    await a.next("request_offered");
    host.send("revoke_control", { ...grant, reason: "host_reclaimed" });
    assert.equal((await a.next("offer_cleared")).reason, "suspended");
    const toHost = await host.next("request_offered", m => m.targetRequestId === entry.requestId);
    assert.ok(toHost);
});

test("30 requester cancels during an offer -> runner gets offer_cleared(cancelled)", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    const entry = await env.request(guest);
    await host.next("request_offered");
    guest.send("release_control", { controllerId: entry.controllerId, requestId: entry.requestId, grantId: "" });
    const cleared = await host.next("offer_cleared");
    assert.equal(cleared.reason, "cancelled");
    assert.equal(cleared.targetRequestId, entry.requestId);
});

test("31 approval_state with a non-boolean closes the host", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: "yes" });
    assert.equal((await host.waitClosed()).code, 1008);
});

test("32 no offer during a countdown", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const a = await env.guest(host);
    const b = await env.guest(host);
    await env.watch(host, a);
    await env.watch(host, b);
    const entry = await env.request(a, "A");
    await host.next("request_offered");
    host.send("approve_control", { controllerId: entry.controllerId, requestId: entry.requestId });
    await a.next("control_granted");   // granted, not started (no play_ready yet)
    host.drop("request_offered");
    await env.request(b, "B");
    await host.none("request_offered");
    await a.none("request_offered", 0, m => !!m.targetRequestId);
});

// ---------- kept from protocol 8 ----------

test("input reaches the host only while the grant is active", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.play(host, guest);
    const input = await host.next("input");
    assert.equal(input.grantId, guest.grant.grantId);
});

test("temple actions and puzzle events reach the current room", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.play(host, guest);
    guest.keepInput(false);
    guest.send("input", { ...guest.grant, sequence: ++guest.sequence, x: 0, y: 0, interact: true, journal: false });
    let input = await host.next("input");
    while (input.interact === undefined) input = await host.next("input");
    assert.equal(input.interact, true);
    assert.equal(input.journal, false);
    host.send("run_event", { kind: "puzzle_solved", text: "수호신의 방 해결!" });
    assert.equal((await guest.next("run_event")).kind, "puzzle_solved");
    guest.send("input", { ...guest.grant, sequence: ++guest.sequence, x: 0, y: 0, interact: "yes" });
    assert.equal((await host.next("control_revoked")).reason, "invalid_input");
});

test("guest release returns control (controller_stopped)", async env => {
    const host = await env.host();
    host.send("approval_state", { allowed: true });
    const guest = await env.guest(host);
    await env.watch(host, guest);
    await env.play(host, guest);
    guest.keepInput(false);
    guest.send("release_control", guest.grant);
    assert.equal((await host.next("control_revoked")).reason, "controller_stopped");
});

test("protocol 8 host is refused", async env => {
    const socket = new WebSocket(`ws://127.0.0.1:${env.port}/host`, {
        headers: { "x-nawaba-host-key": env.hostKey, "x-nawaba-protocol": "8" } });
    const client = new Client(socket);
    const closed = await client.waitClosed();
    assert.equal(closed.code, 1008);
});

test("closing the host closes the room for guests", async env => {
    const host = await env.host();
    const guest = await env.guest(host);
    host.close();
    assert.equal((await guest.waitClosed()).reason, "Room closed");
});

// ---------- C. game players: room code, seats ----------

const CODE = /^[A-HJ-NP-Z2-9]{6}$/;
const otherCode = code => (code === "AAAAAA" ? "BBBBBB" : "AAAAAA");

test("C1 every room gets its own 6-character code", async env => {
    const a = await env.host(), b = await env.host();
    assert.match(a.code, CODE);
    assert.match(b.code, CODE);
    assert.notEqual(a.code, b.code);
});

test("C2 a game player joins with the code; the host learns nickname and build", async env => {
    const host = await env.host();
    const player = await env.open(`ws://127.0.0.1:${env.port}/player`);
    player.socket.send(JSON.stringify({ type: "player_hello", protocolVersion: PROTOCOL,
        roomCode: host.code.toLowerCase(), nickname: " Mina ", gameBuild: "10-0.3.1" }));
    const welcome = await player.next("player_welcome");
    assert.equal(welcome.roomId, host.roomId);
    assert.match(welcome.playerId, /^[0-9a-f-]{36}$/);
    const joined = await host.next("player_joined");
    assert.deepEqual([joined.playerId, joined.nickname, joined.gameBuild], [welcome.playerId, "Mina", "10-0.3.1"]);
});

test("C3 unknown code -> no_room; other protocol -> protocol_mismatch; bad fields -> invalid", async env => {
    const host = await env.host();
    assert.equal((await env.player(null, { code: otherCode(host.code) })).failedWith, "no_room");
    assert.equal((await env.player(null, { code: "12" })).failedWith, "no_room");
    assert.equal((await env.player(host, { protocolVersion: 9 })).failedWith, "protocol_mismatch");
    assert.equal((await env.player(host, { nickname: "" })).failedWith, "invalid");
    assert.equal((await env.player(host, { gameBuild: "bad build!" })).failedWith, "invalid");
});

test("C4 web guests and game players share 4 seats", async env => {
    const host = await env.host();
    await env.guest(host);
    await env.guest(host);
    assert.ok((await env.player(host)).playerId);
    assert.ok((await env.player(host)).playerId);
    assert.equal((await env.player(host)).failedWith, "room_full");
    const web = await env.guest(host);
    assert.equal(web.rejectedWith.reason, "Room full");
});

test("C5 too many wrong codes from one address -> rate_limited, even with the right code", async env => {
    const host = await env.host();
    for (let i = 0; i < 3; i++)
        assert.equal((await env.player(null, { code: otherCode(host.code) })).failedWith, "no_room");
    assert.equal((await env.player(host)).failedWith, "rate_limited");
}, { joinFailuresPerMinute: 3 });

test("C6 the code ends with the room; players hear room_closed", async env => {
    const host = await env.host();
    const player = await env.player(host);
    const code = host.code;
    host.close();
    await player.next("room_closed");
    assert.equal((await player.waitClosed()).reason, "Room closed");
    assert.equal((await env.player(null, { code })).failedWith, "no_room");
});

test("C7 a leaving player -> player_left(left)", async env => {
    const host = await env.host();
    const player = await env.player(host);
    player.close();
    const left = await host.next("player_left");
    assert.deepEqual([left.playerId, left.reason], [player.playerId, "left"]);
});

test("C8 the host removes a player (build_mismatch)", async env => {
    const host = await env.host();
    const player = await env.player(host);
    host.send("remove_player", { playerId: player.playerId, reason: "build_mismatch" });
    assert.equal((await player.next("removed")).reason, "build_mismatch");
    await player.waitClosed();
    assert.equal((await host.next("player_left")).reason, "build_mismatch");
});

test("C9 web-only messages from a game player are ignored", async env => {
    const host = await env.host();
    const player = await env.player(host);
    host.send("approval_state", { allowed: true });
    player.send("request_control", { nickname: "X" });
    player.send("video_ready", { videoId: randomUUID() });
    await host.none("request_offered", 300);
    await host.none("queue_status", 0, m => m.queue.length > 0);
    assert.equal(player.closed, null);
});

// ---------- D. game relay ----------

const gameMsg = (client, to, cls, payload) => client.send("game_msg", { to, cls, payload });

test("D1 player -> host: the server fills in from", async env => {
    const host = await env.host();
    const player = await env.player(host);
    player.send("game_msg", { to: "host", cls: "reliable", payload: "{\"t\":\"hello\"}", from: "host" });
    const got = await host.next("game_msg");
    assert.deepEqual([got.from, got.cls, got.payload], [player.playerId, "reliable", "{\"t\":\"hello\"}"]);
});

test("D2 host -> one player, or all players; never web guests", async env => {
    const host = await env.host();
    const web = await env.guest(host);
    const a = await env.player(host), b = await env.player(host);
    gameMsg(host, a.playerId, "reliable", "only-a");
    const got = await a.next("game_msg");
    assert.deepEqual([got.from, got.payload], ["host", "only-a"]);
    gameMsg(host, "players", "state", "everyone");
    assert.equal((await a.next("game_msg")).payload, "everyone");
    assert.equal((await b.next("game_msg")).payload, "everyone");
    await b.none("game_msg", 200, m => m.payload === "only-a");
    await web.none("game_msg", 0);
    gameMsg(host, randomUUID(), "reliable", "nobody");   // unknown player: ignored
    await sleep(100);
    assert.equal(host.closed, null);
});

test("D3 a player can only address the host", async env => {
    const host = await env.host();
    const a = await env.player(host), b = await env.player(host);
    gameMsg(a, b.playerId, "reliable", "sneaky");
    assert.equal((await a.waitClosed()).code, 1008);
    await b.none("game_msg", 200);
});

test("D4 malformed envelopes close the sender", async env => {
    const host = await env.host();
    const cases = [
        { to: "host", cls: "fast", payload: "x" },
        { to: "host", cls: "state", payload: { t: 1 } },
        { to: "host", cls: "state", payload: "" },
        { to: "host", cls: "reliable", payload: "x".repeat(8193) }];
    for (const extra of cases) {
        const player = await env.player(host);
        player.send("game_msg", extra);
        assert.equal((await player.waitClosed()).code, 1008, JSON.stringify(extra).slice(0, 60));
        await host.next("player_left");
    }
    host.send("game_msg", { to: "someone", cls: "state", payload: "x" });
    assert.equal((await host.waitClosed()).code, 1008);
});

test("D5 over the rate: state is dropped, reliable all arrives in order", async env => {
    const host = await env.host();
    const player = await env.player(host);
    for (let i = 0; i < 6; i++) gameMsg(player, "host", "state", `s${i}`);
    for (let i = 0; i < 3; i++) gameMsg(player, "host", "reliable", `r${i}`);
    await sleep(300);
    const got = host.messages.filter(m => m.type === "game_msg").map(m => m.payload);
    assert.deepEqual(got.filter(p => p.startsWith("s")), ["s0", "s1", "s2"]);
    assert.deepEqual(got.filter(p => p.startsWith("r")), ["r0", "r1", "r2"]);
    assert.equal(player.closed, null);
}, { gameStatePerSecond: 3, gameReliablePerSecond: 3 });

test("D6 reliable over the rate closes the sender (rate_limited), nothing is silently lost", async env => {
    const host = await env.host();
    const player = await env.player(host);
    for (let i = 0; i < 5; i++) gameMsg(player, "host", "reliable", `r${i}`);
    assert.equal((await player.waitClosed()).reason, "rate_limited");
    assert.equal((await host.next("player_left")).reason, "rate_limited");
    const got = host.messages.filter(m => m.type === "game_msg").map(m => m.payload);
    assert.deepEqual(got, ["r0", "r1", "r2"]);
}, { gameReliablePerSecond: 3 });

const backlog = { bytes: 0 };
test("D7 backed-up receiver: state dropped, reliable kept; far behind -> slow_consumer", async env => {
    const host = await env.host();
    const player = await env.player(host);
    backlog.bytes = 300000;
    gameMsg(host, player.playerId, "state", "late-state");
    gameMsg(host, player.playerId, "reliable", "kept");
    assert.equal((await player.next("game_msg")).payload, "kept");
    await player.none("game_msg", 150, m => m.payload === "late-state");
    backlog.bytes = 2000000;
    gameMsg(host, player.playerId, "reliable", "too-late");
    assert.equal((await player.waitClosed()).reason, "slow_consumer");
    backlog.bytes = 0;
    assert.equal((await host.next("player_left")).reason, "slow_consumer");
}, { bufferedAmount: () => backlog.bytes });

// ---------- E. game players' turns through the host (protocol 11) ----------

const forPlayer = player => m => m.forPlayer === player.playerId;

// Host-runner approves a game player's request -> the host gets the player's grant (kind player).
async function playerTurn(env, host, player) {
    host.send("approval_state", { allowed: true });
    host.send("proxy_request", { playerId: player.playerId });
    const received = await host.next("request_received", forPlayer(player));
    const offered = await host.next("request_offered", m => !m.forPlayer && m.targetRequestId === received.requestId);
    host.send("approve_control", { controllerId: offered.targetControllerId, requestId: offered.targetRequestId });
    const granted = await host.next("control_granted", forPlayer(player));
    assert.equal(granted.kind, "player");
    host.send("proxy_started", { playerId: player.playerId, grantId: granted.grantId });
    await host.next("control_started", forPlayer(player));
    return granted;
}

test("E1 a game player's request: same queue, everything for them goes to the host (forPlayer)", async env => {
    const host = await env.host();
    const player = await env.player(host);
    host.send("proxy_request", { playerId: player.playerId });
    const received = await host.next("request_received", forPlayer(player));
    assert.equal(received.controllerId, player.playerId);
    const status = await host.next("queue_status", m => m.queue.length === 1);
    assert.equal(status.queue[0].kind, "player");
    await host.next("queue_position", forPlayer(player));
    await player.none("request_received", 100);   // the player's own socket hears nothing of it
});

test("E2 host approves -> player's grant (no video), active on proxy_started", async env => {
    const host = await env.host();
    const player = await env.player(host);
    const granted = await playerTurn(env, host, player);
    assert.equal(granted.controllerId, player.playerId);
});

test("E3 a game player runner is offered the next request and approves it (proxy_approve)", async env => {
    const host = await env.host();
    const player = await env.player(host);
    await playerTurn(env, host, player);
    const guest = await env.guest(host);
    await env.watch(host, guest);
    const entry = await env.request(guest, "Web");
    const offer = await host.next("request_offered", m => m.forPlayer === player.playerId && m.targetRequestId === entry.requestId);
    host.send("proxy_approve", { playerId: player.playerId, targetRequestId: offer.targetRequestId });
    await host.next("offer_cleared", forPlayer(player));
    const approved = await host.next("runner_approved");
    host.send("approve_control", { controllerId: approved.controllerId, requestId: approved.requestId });
    assert.equal((await host.next("control_revoked", forPlayer(player))).reason, "handed_over");
    await guest.next("control_granted");
});

test("E4 the runner player leaving gives the turn back (R7); their request ends too", async env => {
    const host = await env.host();
    const player = await env.player(host);
    await playerTurn(env, host, player);
    player.close();
    assert.equal((await host.next("control_revoked", forPlayer(player))).reason, "controller_disconnected");
    const other = await env.player(host);
    host.send("proxy_request", { playerId: other.playerId });
    await host.next("request_received", forPlayer(other));
    other.close();
    await host.next("queue_status", m => m.queue.length === 0);
});

test("E5 proxy_release ends the turn; proxy_cancel leaves the queue", async env => {
    const host = await env.host();
    const player = await env.player(host);
    await playerTurn(env, host, player);
    host.send("proxy_release", { playerId: player.playerId });
    assert.equal((await host.next("control_revoked", forPlayer(player))).reason, "controller_stopped");
    host.send("proxy_request", { playerId: player.playerId });
    await host.next("request_received", forPlayer(player));
    host.send("proxy_cancel", { playerId: player.playerId });
    assert.equal((await host.next("request_rejected", forPlayer(player))).reason, "controller_stopped");
});

test("E6 a game player's turn has no web input timeout", async env => {
    const host = await env.host();
    const player = await env.player(host);
    await playerTurn(env, host, player);
    await host.none("control_revoked", 1300);   // inputTimeout is 1000 ms in these tests
});

test("E7 a second request of a waiting player is ignored (R4); unknown players are ignored", async env => {
    const host = await env.host();
    const player = await env.player(host);
    host.send("proxy_request", { playerId: player.playerId });
    await host.next("request_received", forPlayer(player));
    host.send("proxy_request", { playerId: player.playerId });
    host.send("proxy_request", { playerId: randomUUID() });
    await host.none("request_received", 200);
    host.send("proxy_request", { playerId: "nope" });
    assert.equal((await host.waitClosed()).code, 1008);
});

test("E8 the host cannot approve directly while a game player is the runner (R9)", async env => {
    const host = await env.host();
    const player = await env.player(host);
    await playerTurn(env, host, player);
    const other = await env.player(host);
    host.send("proxy_request", { playerId: other.playerId });
    const received = await host.next("request_received", forPlayer(other));
    host.send("approve_control", { controllerId: received.controllerId, requestId: received.requestId });
    assert.equal((await host.next("request_rejected", m => !m.forPlayer)).reason, "not_available");
});

// ---------- runner ----------

test("Playtest hosting is opt-in", async env => {
    const host = await env.open(`ws://127.0.0.1:${env.port}/playtest-host`, { "x-nawaba-protocol": String(PROTOCOL) });
    assert.equal((await host.waitClosed()).code, 1008);
});

test("Playtest host accepts game and web guests; legacy hosts still require their key", async env => {
    const host = await env.host(true);
    assert.ok((await env.player(host)).playerId);
    assert.ok((await env.guest(host)).controllerId);
    const headers = { "x-nawaba-protocol": String(PROTOCOL) };
    const legacy = await env.open(`ws://127.0.0.1:${env.port}/host`, headers);
    assert.equal((await legacy.waitClosed()).code, 1008);
    await env.host(true);
    const third = await env.open(`ws://127.0.0.1:${env.port}/playtest-host`, headers);
    assert.equal((await third.waitClosed()).code, 1013);
}, { allowPlaytestHosting: true });

(async () => {
    let failed = 0;
    for (const { name, body, options } of tests) {
        const env = await startServer(options);
        try {
            await body(env);
            console.log(`ok   ${name}`);
        } catch (error) {
            failed++;
            console.log(`FAIL ${name}\n     ${error && error.stack ? error.stack.split("\n").slice(0, 3).join("\n     ") : error}`);
        } finally {
            await env.close();
        }
    }
    console.log(`\n${tests.length - failed}/${tests.length} passed`);
    process.exitCode = failed ? 1 : 0;
})();
