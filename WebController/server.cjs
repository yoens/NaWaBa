"use strict";

const http = require("node:http");
const fs = require("node:fs");
const path = require("node:path");
const { randomUUID, randomBytes, randomInt, timingSafeEqual } = require("node:crypto");
const { readServerConfig, sanitizeIceServers } = require("./server-config.cjs");

// Protocol 11: update server.cjs, index.html and RemoteInputGateway.cs together.
// Each room belongs to one live host connection. No client can select another
// room after authentication. This in-memory registry is for ONE server process.
//
// Protocol 9 (NAWABA_SPEC_v9):
//  A. Every web guest (at most 4) watches the host's screen from the moment they join. Video is
//     per guest ("viewer", its own viewerId and one peer per videoId attempt), not per grant: a
//     grant only ever goes to a guest whose video already plays, and is never renegotiated.
//  B. Requests are offered to the current runner (the guest holding the grant, else the host),
//     who has 10 s to approve; a web runner's approval is carried out by the host
//     (runner_approved -> approve_control). Only the host can take control back.
//
// Protocol 10 (NAWABA_SPEC_GameMultiplayer_v2, step 1):
//  C. Every room gets a 6-character code (room_code). Game players join with it on /player
//     (player_hello -> player_welcome / join_failed). Web guests + game players <= maxParticipants.
//  D. game_msg relays an opaque payload string between the host and its game players (never to
//     web guests). The server fills in "from" and only applies the class policy: "state" may be
//     dropped (rate or a backed-up receiver), "reliable" is never dropped - a sender over its
//     limit is closed (rate_limited), a receiver too far behind is closed (slow_consumer).
//
// Protocol 11 (NAWABA_SPEC_GameMultiplayer_v2 step 3):
//  E. Game players request, cancel, approve and give back turns through the host (proxy_*): one
//     queue and the same R1-R9 rules as web guests. A queue entry / grant of a game player has
//     kind "player"; everything meant for that player goes to the host marked forPlayer, and the
//     host passes it on. A player's grant has no video: it becomes active when the host reports
//     the player's PC ready (proxy_started), and the player leaving ends it (R7).
function createApplication(options = {}) {
    const PROTOCOL = 11;
    const { hostKey } = options;
    const validKey = key => typeof key === "string" && /^[a-f0-9]{64}$/.test(key);
    if (!validKey(hostKey)) throw new Error("A 32-byte host key is required.");
    const matchesKey = (value, expected) => validKey(value) &&
        timingSafeEqual(Buffer.from(value, "hex"), Buffer.from(expected, "hex"));
    const { WebSocket, WebSocketServer } = options.socketLibrary || require("ws");
    const authTimeout = options.authTimeout ?? 3000;
    const inputTimeout = options.inputTimeout ?? 500;
    const readyTimeout = options.readyTimeout ?? 60000;
    const videoTimeout = options.videoTimeout ?? 1500;
    const startDelay = options.startDelay ?? 3000;
    // A controller carried into the next stage must be ready to play again within this time.
    const transitionTimeout = options.transitionTimeout ?? 30000;
    // How long the runner has to approve the request shown to them (R3).
    const offerTimeout = options.offerTimeout ?? 10000;
    // A web runner's approval waits this long for the host to carry it out.
    const handoverTimeout = options.handoverTimeout ?? 3000;
    // A guest's "reconnect video" button: at most once per this many ms.
    const retryInterval = options.retryInterval ?? 5000;
    const heartbeatMs = options.heartbeatMs ?? 20000;
    const maxRooms = options.maxRooms ?? 8;
    const maxConnections = options.maxConnections ?? 96;
    // Web guests per room (V1): every one of them receives its own video stream from the host.
    const maxParticipants = options.maxParticipants ?? 4;
    // Game relay (D): payload size, per-sender rates, receiver backlog limits.
    const gamePayloadMax = options.gamePayloadMax ?? 8192;
    const gameStatePerSecond = options.gameStatePerSecond ?? 60;
    const gameReliablePerSecond = options.gameReliablePerSecond ?? 40;
    const stateDropBytes = options.stateDropBytes ?? 262144;
    const slowConsumerBytes = options.slowConsumerBytes ?? 1048576;
    const bufferedAmount = options.bufferedAmount || (socket => socket.bufferedAmount);
    // Room code guessing (C): failed joins per client address per minute.
    const joinFailuresPerMinute = options.joinFailuresPerMinute ?? 10;
    // Behind a proxy (Render) the client address is the last X-Forwarded-For entry (added by
    // the proxy itself; earlier entries come from the client and can be forged).
    const trustProxy = options.trustProxy === true;
    const log = options.log || console.log;
    // STUN/TURN servers handed to both the Unity host and the browsers (same list for both).
    const iceServers = sanitizeIceServers(options.iceServers) ||
        // Several public STUN servers: if one is blocked or slow on a PC, another still answers.
        [{ urls: ["stun:stun.l.google.com:19302", "stun:stun1.l.google.com:19302", "stun:stun.cloudflare.com:3478"] }];
    const rooms = new Map();
    const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
    const validUuid = value => typeof value === "string" && UUID.test(value);
    // No I, O, 0, 1 (easy to confuse when read out).
    const CODE_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    const ROOM_CODE = /^[A-HJ-NP-Z2-9]{6}$/;
    const roomsByCode = new Map();
    const joinFailures = new Map();   // client address -> failure times (ms)


    const server = http.createServer((request, response) => {
        if (request.url === "/healthz") {
            response.writeHead(200, { "Content-Type": "application/json", "Cache-Control": "no-store" });
            response.end('{"ok":true}');
            return;
        }
        if (request.url === "/room-video.js") {
            fs.readFile(path.join(__dirname, "room-video.js"), (error, data) => {
                response.writeHead(error ? 500 : 200, { "Content-Type": "text/javascript; charset=utf-8",
                    "Cache-Control": "no-store", "X-Content-Type-Options": "nosniff" });
                response.end(error ? "Video script unavailable" : data);
            });
            return;
        }
        if (request.url !== "/" && request.url !== "/index.html") {
            response.writeHead(404);
            response.end("Not Found");
            return;
        }
        fs.readFile(path.join(__dirname, "index.html"), (error, data) => {
            response.writeHead(error ? 500 : 200, {
                "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store",
                "Referrer-Policy": "no-referrer", "X-Content-Type-Options": "nosniff"
            });
            response.end(error ? "Cannot read index.html" : data);
        });
    });
    const wss = new WebSocketServer({ server, maxPayload: 65536 });
    // Never derive this from incoming Host or X-Forwarded-* headers.
    const origin = () => options.publicOrigin || `http://127.0.0.1:${server.address().port}`;

    function send(room, socket, message) {
        if (!socket || socket.readyState !== WebSocket.OPEN) return false;
        if (socket.bufferedAmount > 131072) { socket.terminate(); return false; }
        try {
            socket.send(JSON.stringify({ ...message, protocolVersion: PROTOCOL, roomId: room.id }));
            return true;
        } catch {
            socket.terminate();
            return false;
        }
    }
    // Socket of one participant, or null. Request/grant messages go only to their owner.
    function participant(room, controllerId) {
        return (controllerId && room.participants.get(controllerId)) || null;
    }
    function isOpen(socket) {
        return !!socket && socket.readyState === WebSocket.OPEN;
    }
    // A queue entry / grant / offer runner of a game player (E): the host speaks for them.
    function playerRecord(record) {
        return !!record && record.kind === "player";
    }
    // To the owner of a request or grant: the web guest, or the host for a game player.
    function sendOwner(room, record, message) {
        if (!record) return false;
        if (playerRecord(record)) return send(room, room.host, { ...message, forPlayer: record.controllerId });
        return send(room, participant(room, record.controllerId), message);
    }
    function ownerAlive(room, record) {
        if (!record) return false;
        return playerRecord(record) ? room.players.has(record.controllerId) && isOpen(room.host)
            : isOpen(participant(room, record.controllerId));
    }
    // Room-wide messages (stage, host state, headcount) go to every participant.
    function broadcast(room, message) {
        for (const socket of room.participants.values()) send(room, socket, message);
    }
    // Opt-in keeps older Unity builds compatible: they reject unknown message types.
    function notifyParticipants(room) {
        if (room.closed) return;
        const participantCount = room.participants.size;
        if (room.reportGuestStatus)
            send(room, room.host, { type: "controller_status", guestConnected: participantCount > 0, participantCount });
        broadcast(room, { type: "room_status", participantCount });
    }
    function ids(record) {
        return { controllerId: record.controllerId, requestId: record.requestId,
            grantId: record.grantId || "", nickname: record.nickname };
    }
    // Request list: first come, first served. An entry leaves when approved, cancelled, removed
    // by the host, expired (not approved by the runner in time) or when its owner leaves.
    function queueIndex(room, controllerId) {
        return room.queue.findIndex(entry => entry.controllerId === controllerId);
    }
    function publishQueue(room) {
        if (room.closed) return;
        send(room, room.host, { type: "queue_status",
            queue: room.queue.map(entry => ({ ...ids(entry), kind: entry.kind || "web" })) });
        room.queue.forEach((entry, index) => sendOwner(room, entry,
            { type: "queue_position", ...ids(entry), position: index + 1, total: room.queue.length }));
    }
    // Removes one entry. The owner is told why unless they already left.
    function dropRequest(room, controllerId, reason, tellOwner = true) {
        const index = queueIndex(room, controllerId);
        if (index < 0) return false;
        const [entry] = room.queue.splice(index, 1);
        if (tellOwner) sendOwner(room, entry, { type: "request_rejected", ...ids(entry), reason });
        publishQueue(room);
        return true;
    }
    function revoke(room, reason) {
        const previous = room.grant;
        if (!previous) return;
        room.grant = null; // Invalidate before notifying either peer.
        const message = { type: "control_revoked", ...ids(previous), reason };
        if (playerRecord(previous)) sendOwner(room, previous, message);   // the host, once
        else {
            send(room, room.host, message);
            send(room, participant(room, previous.controllerId), message);
        }
        log(`[room ${room.id}] revoked: ${reason}`);
    }
    function matches(message, record) {
        return record && message.controllerId === record.controllerId &&
            message.requestId === record.requestId;
    }
    function matchesGrant(room, message) {
        return matches(message, room.grant) && message.grantId === room.grant.grantId;
    }
    function parse(socket, data, isBinary, room = null) {
        if (socket.readyState !== WebSocket.OPEN) return null;
        try {
            if (isBinary) throw new Error();
            const message = JSON.parse(data.toString());
            if (!message || typeof message !== "object" || Array.isArray(message) ||
                message.protocolVersion !== PROTOCOL || typeof message.type !== "string") throw new Error();
            // The socket's captured room is authoritative, never the message's room ID.
            if (room && message.roomId !== room.id) {
                socket.close(1008, "Room mismatch");
                return null;
            }
            return message;
        } catch {
            socket.close(1008, "Invalid message or protocol version");
            return null;
        }
    }
    function validSdp(value) {
        return typeof value === "string" && Buffer.byteLength(value, "utf8") <= 60000 &&
            value.startsWith("v=0") && value.includes("m=video");
    }

    // ---------- game players (C, D) ----------

    function newRoomCode() {
        let code;
        do {
            code = "";
            for (let i = 0; i < 6; i++) code += CODE_ALPHABET[randomInt(CODE_ALPHABET.length)];
        } while (roomsByCode.has(code));
        return code;
    }
    // Web guests and game players share the room's seats.
    function seatsTaken(room) {
        return room.participants.size + room.players.size;
    }
    function clientAddress(request) {
        if (trustProxy) {
            const forwarded = String(request.headers["x-forwarded-for"] || "").split(",")
                .map(part => part.trim()).filter(Boolean);
            if (forwarded.length) return forwarded[forwarded.length - 1];
        }
        return request.socket.remoteAddress || "?";
    }
    function recentFailures(address, now) {
        const list = (joinFailures.get(address) || []).filter(at => now - at < 60000);
        if (list.length) joinFailures.set(address, list); else joinFailures.delete(address);
        return list;
    }
    // Before a room is known (join_failed): no roomId.
    function sendRaw(socket, message) {
        if (!isOpen(socket)) return;
        try { socket.send(JSON.stringify({ ...message, protocolVersion: PROTOCOL })); } catch { socket.terminate(); }
    }
    function validNickname(value) {
        return typeof value === "string" && value.trim().length >= 1 && value.trim().length <= 20 &&
            !/[\u0000-\u001f\u007f]/.test(value);
    }
    function validBuild(value) {
        return typeof value === "string" && /^[A-Za-z0-9._+-]{1,64}$/.test(value);
    }
    // Per sender and second: "state" over the limit is dropped, "reliable" over it closes the sender.
    function gameLimiter() {
        let windowAt = performance.now(), state = 0, reliable = 0;
        return cls => {
            const now = performance.now();
            if (now - windowAt >= 1000) { windowAt = now; state = 0; reliable = 0; }
            if (cls === "state") return ++state <= gameStatePerSecond ? "send" : "drop";
            return ++reliable <= gameReliablePerSecond ? "send" : "close";
        };
    }
    // Checks a game_msg envelope; null = malformed (the sender is closed).
    function gameEnvelope(message) {
        if (message.cls !== "state" && message.cls !== "reliable") return null;
        if (typeof message.payload !== "string" || message.payload.length === 0 ||
            Buffer.byteLength(message.payload, "utf8") > gamePayloadMax) return null;
        return { cls: message.cls, payload: message.payload };
    }
    // Delivers one relayed message. A receiver that is far behind is closed (never a silent
    // loss of reliable data); state for a backed-up receiver is dropped.
    function deliverGame(room, socket, from, envelope) {
        if (!isOpen(socket)) return false;
        const backlog = bufferedAmount(socket);
        if (backlog > slowConsumerBytes) {
            socket.closeReason = "slow_consumer";
            socket.close(1013, "slow_consumer");
            return false;
        }
        if (envelope.cls === "state" && backlog > stateDropBytes) return false;
        try {
            socket.send(JSON.stringify({ type: "game_msg", from, cls: envelope.cls, payload: envelope.payload,
                protocolVersion: PROTOCOL, roomId: room.id }));
            return true;
        } catch {
            socket.terminate();
            return false;
        }
    }

    // ---------- viewers (A) ----------

    function viewerById(room, viewerId) {
        for (const [controllerId, viewer] of room.viewers)
            if (viewer.viewerId === viewerId) return { controllerId, viewer };
        return null;
    }
    function grantViewer(room) {
        return room.grant ? room.viewers.get(room.grant.controllerId) || null : null;
    }
    // The video of this guest plays (first frame shown) and is still arriving.
    function videoFresh(viewer, now) {
        return !!viewer && viewer.state === "ready" && now - viewer.lastVideoAt < videoTimeout;
    }

    // ---------- runner offers (B) ----------

    // Who approves requests right now: "host", a guest's controllerId, or null while a grant is
    // being set up (approved, counting down, changing stage): nobody is offered anything then.
    function runnerOf(room) {
        if (!room.grant) return "host";
        return room.grant.active && !room.grant.transitioning ? room.grant.controllerId : null;
    }
    // The runner of an offer: "host", or the grant owner (web guest or game player).
    function runnerRecord(room, runner) {
        if (runner === "host") return null;
        return room.grant && room.grant.controllerId === runner ? room.grant : { controllerId: runner, kind: "web" };
    }
    function sendRunner(room, offer, message) {
        if (offer.runner === "host") return send(room, room.host, message);
        return sendOwner(room, offer.runnerRecord, message);
    }
    function canOffer(room) {
        const front = room.queue[0];
        return room.approvalAllowed && !!front && ownerAlive(room, front) &&
            (playerRecord(front) || room.viewers.get(front.controllerId)?.state === "ready") &&
            isOpen(room.host) && room.pendingHandover === null && runnerOf(room) !== null;
    }
    function clearOffer(room, reason) {
        const offer = room.offer;
        if (!offer) return;
        room.offer = null;
        sendRunner(room, offer, { type: "offer_cleared", targetRequestId: offer.requestId, reason });
    }
    function makeOffer(room, now) {
        const front = room.queue[0];
        const runner = runnerOf(room);
        room.offer = { controllerId: front.controllerId, requestId: front.requestId, nickname: front.nickname,
            runner, runnerRecord: runnerRecord(room, runner), offeredAt: now, deadline: now + offerTimeout };
        sendRunner(room, room.offer, { type: "request_offered", targetControllerId: front.controllerId,
            targetRequestId: front.requestId, nickname: front.nickname, expiresInMs: offerTimeout });
        sendOwner(room, front, { type: "request_offered", ...ids(front),
            expiresInMs: offerTimeout, toHost: runner === "host" });
    }
    function updateOffer(room, now) {
        const front = room.queue[0];
        const handover = room.pendingHandover;
        if (handover && (now - handover.at > handoverTimeout || !front || front.requestId !== handover.requestId))
            room.pendingHandover = null; // Not carried out: the request stays and is offered again.
        const offer = room.offer;
        if (offer) {
            const sameFront = !!front && front.requestId === offer.requestId;
            if (!sameFront) clearOffer(room, "cancelled");
            else if (!canOffer(room) || runnerOf(room) !== offer.runner) clearOffer(room, "suspended");
            else if (now >= offer.deadline) {
                clearOffer(room, "expired");
                dropRequest(room, offer.controllerId, "request_expired");
            }
        }
        if (!room.offer && canOffer(room)) makeOffer(room, now);
    }

    // ---------- grants ----------

    // Gives the front request control (it is offered to, or was approved by, the runner).
    function grantFront(room, revokeReason) {
        const owner = participant(room, room.queue[0].controllerId);
        if (room.grant) revoke(room, revokeReason);
        const approved = room.queue.shift();
        publishQueue(room);
        room.grant = { ...approved, grantId: randomUUID(), active: false, transitioning: false,
            approvedAt: performance.now(), startAt: null, lastInputAt: 0, lastSequence: -1 };
        if (playerRecord(approved)) {
            // No video: the host moves the turn to the player's PC and reports proxy_started.
            if (!sendOwner(room, room.grant, { type: "control_granted", ...ids(room.grant), kind: "player" }))
                revoke(room, "connection_lost");
            return;
        }
        const viewer = room.viewers.get(approved.controllerId);
        const forGuest = { type: "control_granted", ...ids(room.grant) };
        if (!send(room, room.host, { ...forGuest, viewerId: viewer ? viewer.viewerId : "" }) || !send(room, owner, forGuest))
            revoke(room, "connection_lost");
    }

    function closeRoom(room) {
        if (room.closed) return;
        room.closed = true;
        rooms.delete(room.id); // Old invites become invalid immediately.
        if (roomsByCode.get(room.code) === room) roomsByCode.delete(room.code);
        room.host = null;
        room.offer = null;
        room.pendingHandover = null;
        for (const entry of room.queue)
            send(room, participant(room, entry.controllerId), { type: "request_rejected", ...ids(entry), reason: "host_disconnected" });
        room.queue = [];
        revoke(room, "host_disconnected");
        broadcast(room, { type: "host_status", hostOnline: false });
        for (const socket of room.participants.values()) socket.close(1000, "Room closed");
        room.participants.clear();
        room.viewers.clear();
        for (const player of room.players.values()) {
            send(room, player.socket, { type: "room_closed" });
            player.socket.close(1000, "Room closed");
        }
        room.players.clear();
        log(`[room ${room.id}] closed`);
    }

    wss.on("connection", (socket, request) => {
        const playtest = request.url === "/playtest-host";
        if (playtest) log("[playtest-host] room creation requested");
        function rejectConnection(code, reason) {
            if (playtest) log(`[playtest-host] rejected: ${reason}`);
            socket.close(code, reason);
        }
        socket.on("error", error => log(`[socket] ${error.message}`));
        if (wss.clients.size > maxConnections) {
            rejectConnection(1013, "Server connection limit");
            return;
        }
        socket.alive = true;
        socket.on("pong", () => { socket.alive = true; });
        let messageWindowAt = performance.now();
        let messagesInWindow = 0;
        let bytesInWindow = 0;
        socket.on("message", data => {
            const now = performance.now();
            if (now - messageWindowAt >= 1000) { messageWindowAt = now; messagesInWindow = 0; bytesInWindow = 0; }
            bytesInWindow += data.length;
            if (++messagesInWindow > 120 || bytesInWindow > 262144) socket.close(1008, "Message rate limit");
        });
        const requestOrigin = request.headers.origin;
        if (requestOrigin && requestOrigin !== origin()) { rejectConnection(1008, "Invalid origin"); return; }

        if (request.url === "/host" || playtest) {
            const address = playtest ? clientAddress(request) : null;
            if (playtest ? options.allowPlaytestHosting !== true : !matchesKey(request.headers["x-nawaba-host-key"], hostKey)) {
                rejectConnection(1008, "Host authentication failed");
                return;
            }
            if (request.headers["x-nawaba-protocol"] !== String(PROTOCOL)) {
                rejectConnection(1008, `Update Unity client to protocol ${PROTOCOL}`);
                return;
            }
            if (rooms.size >= maxRooms) { rejectConnection(1013, "Room limit reached"); return; }
            if (playtest && [...rooms.values()].filter(r => r.playtestAddress === address).length >= 2) {
                rejectConnection(1013, "Playtest room limit reached");
                return;
            }
            let id;
            do { id = randomUUID(); } while (rooms.has(id));
            let joinKey;
            do { joinKey = randomBytes(32).toString("hex"); } while (joinKey === hostKey);
            const room = { id, joinKey, code: newRoomCode(), host: socket, playtestAddress: address, participants: new Map(), viewers: new Map(),
                players: new Map(), hostGameLimit: gameLimiter(),
                queue: [], grant: null, closed: false,
                approvalAllowed: false, offer: null, pendingHandover: null,
                stage: { stageId: "lobby", stageName: "", controls: "" },
                reportGuestStatus: request.headers["x-nawaba-guest-status"] === "1" };
            rooms.set(id, room);
            roomsByCode.set(room.code, room);
            send(room, socket, { type: "host_hello", inviteUrl: `${origin()}/#room=${id}&join=${joinKey}`,
                guestStatusSupported: room.reportGuestStatus, guestConnected: false, participantCount: 0,
                iceServers });
            send(room, socket, { type: "room_code", code: room.code });
            log(`[room ${id}] created`);
            socket.on("message", (data, binary) => {
                if (room.closed || room.host !== socket) return;
                const message = parse(socket, data, binary, room);
                if (!message) return;
                if (message.type === "approval_state") {
                    // Whether the current stage allows a handover now (the runner is offered requests only then).
                    if (typeof message.allowed !== "boolean") { socket.close(1008, "Invalid approval state"); return; }
                    room.approvalAllowed = message.allowed;
                    updateOffer(room, performance.now());
                    return;
                }
                if (message.type === "approve_control") {
                    const now = performance.now();
                    const front = room.queue[0];
                    const offer = room.offer;
                    const handover = room.pendingHandover;
                    // (a) the host is the runner and approves the request offered to it.
                    const asRunner = !room.grant && offer && offer.runner === "host" && matches(message, offer);
                    // (b) the host carries out what the web runner approved.
                    const forRunner = !asRunner && handover && matches(message, handover) && now - handover.at <= handoverTimeout;
                    if ((!asRunner && !forRunner) || !matches(message, front) || !ownerAlive(room, front)) {
                        // Includes the host approving directly while a guest is the runner (R9).
                        send(room, socket, { type: "request_rejected", controllerId: message.controllerId,
                            requestId: message.requestId, grantId: "", nickname: "", reason: "not_available" });
                        return;
                    }
                    if (asRunner) {
                        room.offer = null;
                        send(room, socket, { type: "offer_cleared", targetRequestId: offer.requestId, reason: "approved" });
                    } else room.pendingHandover = null;
                    grantFront(room, "handed_over");
                    return;
                }
                if (message.type === "video_offer") {
                    if (!validUuid(message.viewerId) || !validUuid(message.videoId) || !validSdp(message.sdp)) {
                        socket.close(1008, "Invalid video offer");
                        return;
                    }
                    // The viewer may have left meanwhile; a new attempt replaces any earlier one.
                    const found = viewerById(room, message.viewerId);
                    if (!found) return;
                    Object.assign(found.viewer, { videoId: message.videoId, state: "offered", lastVideoAt: 0 });
                    send(room, participant(room, found.controllerId),
                        { type: "video_offer", videoId: message.videoId, sdp: message.sdp });
                    return;
                }
                if (message.type === "video_failed") {
                    if (!validUuid(message.viewerId) || !validUuid(message.videoId)) {
                        socket.close(1008, "Invalid video failure");
                        return;
                    }
                    const found = viewerById(room, message.viewerId);
                    if (!found || found.viewer.videoId !== message.videoId) return;
                    found.viewer.state = "failed";
                    send(room, participant(room, found.controllerId),
                        { type: "video_failed", videoId: message.videoId, reason: "host" });
                    if (room.grant?.controllerId === found.controllerId) revoke(room, "video_failed");
                    return;
                }
                if (message.type === "stage_transition") {
                    // The controller cleared a stage and keeps their turn in the next one. Inputs
                    // stop (grant inactive); the video keeps playing (no renegotiation, V5).
                    if (!matchesGrant(room, message) || !room.grant.active) return;
                    const grant = room.grant;
                    Object.assign(grant, { active: false, transitioning: true, transitionAt: performance.now(), startAt: null });
                    sendOwner(room, grant, { type: "stage_transition", ...ids(grant) });
                    return;
                }
                if (message.type === "resume_control") {
                    // Next stage is ready: same turn, fresh grant ID, play_ready + countdown again.
                    if (!matches(message, room.grant) || !room.grant.transitioning) return;
                    const grant = room.grant;
                    Object.assign(grant, { grantId: randomUUID(), transitioning: false,
                        approvedAt: performance.now(), lastSequence: -1, lastInputAt: 0 });
                    if (playerRecord(grant)) {
                        if (!sendOwner(room, grant, { type: "control_granted", ...ids(grant), resumed: true, kind: "player" }))
                            revoke(room, "connection_lost");
                        return;
                    }
                    const viewer = room.viewers.get(grant.controllerId);
                    const notification = { type: "control_granted", ...ids(grant), resumed: true };
                    if (!send(room, socket, { ...notification, viewerId: viewer ? viewer.viewerId : "" }) ||
                        !send(room, participant(room, grant.controllerId), notification))
                        revoke(room, "connection_lost");
                    return;
                }
                if (message.type === "run_event") {
                    // Display-only game events (fail, clear, final result) for every participant.
                    const kinds = ["failed", "fell", "checkpoint", "puzzle_solved", "stage_cleared", "run_result"];
                    const text = typeof message.text === "string" ? message.text : "";
                    const lines = Array.isArray(message.lines) ? message.lines : [];
                    if (!kinds.includes(message.kind) || text.length > 100 || lines.length > 16 ||
                        !lines.every(line => typeof line === "string" && line.length <= 100)) {
                        socket.close(1008, "Invalid run event");
                        return;
                    }
                    broadcast(room, { type: "run_event", kind: message.kind, text, lines });
                    return;
                }
                if (message.type === "stage_status") {
                    // Display-only: which stage the host is on and which web buttons apply.
                    const stageId = message.stageId;
                    const stageName = typeof message.stageName === "string" ? message.stageName : "";
                    const controls = typeof message.controls === "string" ? message.controls : "";
                    if (typeof stageId !== "string" || !/^[a-z0-9_-]{1,32}$/.test(stageId) ||
                        stageName.length > 40 || !/^[a-z,]{0,40}$/.test(controls)) {
                        socket.close(1008, "Invalid stage status");
                        return;
                    }
                    room.stage = { stageId, stageName, controls };
                    broadcast(room, { type: "stage_status", ...room.stage });
                    return;
                }
                if (message.type === "revoke_control") {
                    // Only the owning host can report an outcome for its currently running grant.
                    if (message.reason === "round_cleared" || message.reason === "round_failed") {
                        if (matchesGrant(room, message) && room.grant.active)
                            revoke(room, message.reason);
                        return;
                    }
                    if (["input_timeout", "video_timeout", "run_complete"].includes(message.reason)) {
                        if (matchesGrant(room, message)) revoke(room, message.reason);
                        return;
                    }
                    if (matches(message, room.grant)) revoke(room, "host_reclaimed");
                    return;
                }
                if (message.type === "remove_request") {
                    const entry = room.queue[queueIndex(room, message.controllerId)];
                    if (matches(message, entry)) dropRequest(room, entry.controllerId, "host_removed");
                    return;
                }
                if (message.type.startsWith("proxy_")) {
                    // A game player's request / turn, carried by the host (E).
                    const playerId = message.playerId;
                    if (!validUuid(playerId)) { socket.close(1008, "Invalid proxy message"); return; }
                    const player = room.players.get(playerId);
                    const now = performance.now();
                    const mine = playerRecord(room.grant) && room.grant.controllerId === playerId;
                    if (message.type === "proxy_request") {
                        // Gone meanwhile, already waiting or already playing: nothing changes (R4).
                        if (!player || queueIndex(room, playerId) >= 0 || mine) return;
                        const entry = { controllerId: playerId, requestId: randomUUID(), nickname: player.nickname,
                            kind: "player", requestedAt: now };
                        room.queue.push(entry);
                        sendOwner(room, entry, { type: "request_received", ...ids(entry) });
                        publishQueue(room);
                        updateOffer(room, now);
                        return;
                    }
                    if (message.type === "proxy_cancel" || message.type === "proxy_release") {
                        if (queueIndex(room, playerId) >= 0) dropRequest(room, playerId, "controller_stopped");
                        if (message.type === "proxy_release" && mine) revoke(room, "controller_stopped");
                        updateOffer(room, now);
                        return;
                    }
                    if (message.type === "proxy_approve") {
                        // The game player who is the runner approves the request offered to them (R1, R5).
                        const offer = room.offer;
                        const target = message.targetRequestId;
                        if (typeof target !== "string" || target.length > 64 || !mine || !room.grant.active ||
                            !offer || offer.runner !== playerId || offer.requestId !== target) return;
                        room.offer = null;
                        room.pendingHandover = { controllerId: offer.controllerId, requestId: offer.requestId, at: now };
                        sendOwner(room, room.grant, { type: "offer_cleared", targetRequestId: offer.requestId, reason: "approved" });
                        send(room, room.host, { type: "runner_approved", controllerId: offer.controllerId,
                            requestId: offer.requestId, nickname: offer.nickname });
                        return;
                    }
                    if (message.type === "proxy_started") {
                        // The player's PC took over (authority_ready): the turn is on.
                        if (!mine || message.grantId !== room.grant.grantId || room.grant.active ||
                            room.grant.transitioning) return;
                        room.grant.active = true;
                        room.grant.lastInputAt = now;
                        sendOwner(room, room.grant, { type: "control_started", ...ids(room.grant) });
                        return;
                    }
                    socket.close(1008, "Invalid proxy message");
                    return;
                }
                if (message.type === "game_msg") {
                    const envelope = gameEnvelope(message);
                    const to = message.to;
                    if (!envelope || (to !== "players" && !validUuid(to))) {
                        socket.close(1008, "Invalid game message");
                        return;
                    }
                    const verdict = room.hostGameLimit(envelope.cls);
                    if (verdict === "close") { socket.close(1008, "rate_limited"); return; }
                    if (verdict === "drop") return;
                    if (to === "players") {
                        for (const [playerId, player] of room.players) deliverGame(room, player.socket, "host", envelope);
                    } else {
                        // The player may have left meanwhile.
                        const player = room.players.get(to);
                        if (player) deliverGame(room, player.socket, "host", envelope);
                    }
                    return;
                }
                if (message.type === "remove_player") {
                    // The host turns a game player away (e.g. another game build).
                    const reasons = ["build_mismatch", "removed"];
                    if (!validUuid(message.playerId) || !reasons.includes(message.reason)) {
                        socket.close(1008, "Invalid player removal");
                        return;
                    }
                    const player = room.players.get(message.playerId);
                    if (!player) return;
                    send(room, player.socket, { type: "removed", reason: message.reason });
                    player.socket.closeReason = message.reason;
                    player.socket.close(1000, "Removed");
                    return;
                }
                socket.close(1008, "Invalid host message");
            });
            socket.on("close", () => closeRoom(room));
            return;
        }

        if (request.url === "/player") {
            acceptPlayer(socket, request);
            return;
        }

        if (request.url !== "/controller" || requestOrigin !== origin()) {
            socket.close(1008, "Invalid controller connection");
            return;
        }
        // Unauthenticated sockets do not occupy a participant slot.
        const authTimer = setTimeout(() => socket.close(1008, "Authentication timeout"), authTimeout);
        authTimer.unref();
        socket.once("close", () => clearTimeout(authTimer));
        socket.once("message", (data, binary) => {
            clearTimeout(authTimer);
            const authentication = parse(socket, data, binary);
            if (!authentication) return;
            const room = typeof authentication.roomId === "string" ? rooms.get(authentication.roomId) : null;
            if (authentication.type !== "join" || !room || room.closed ||
                !room.host || room.host.readyState !== WebSocket.OPEN ||
                !matchesKey(authentication.joinKey, room.joinKey)) {
                socket.close(1008, "Invalid participant link");
                return;
            }
            if (seatsTaken(room) >= maxParticipants) { socket.close(1008, "Room full"); return; }
            // One ID per connection, bound to this socket and room. Nicknames never identify anyone.
            let controllerId;
            do { controllerId = randomUUID(); } while (room.participants.has(controllerId));
            // Video identity: separate from controllerId, the only ID the host's video code sees.
            const viewer = { viewerId: randomUUID(), videoId: "", state: "waiting", lastVideoAt: 0, retryAt: -Infinity };
            room.participants.set(controllerId, socket);
            room.viewers.set(controllerId, viewer);
            send(room, socket, { type: "controller_hello", controllerId, hostOnline: true, iceServers });
            send(room, socket, { type: "stage_status", ...room.stage });
            send(room, room.host, { type: "viewer_joined", viewerId: viewer.viewerId });
            notifyParticipants(room);
            log(`[room ${room.id}] participant joined (${room.participants.size})`);
            // Every grant-scoped message must come from the connection that owns it.
            const ownsGrant = message => matchesGrant(room, message) && room.grant.controllerId === controllerId;
            // A video message about this guest's current attempt (others are stale: ignored).
            const currentVideo = message => {
                if (!validUuid(message.videoId)) { socket.close(1008, "Invalid video message"); return false; }
                return message.videoId === viewer.videoId;
            };
            socket.on("message", (data, binary) => {
                if (room.closed || room.participants.get(controllerId) !== socket) return;
                const message = parse(socket, data, binary, room);
                if (!message) return;
                const now = performance.now();
                if (message.type === "request_control") {
                    // Already waiting or already playing: a second request changes nothing (R4).
                    if (queueIndex(room, controllerId) >= 0 || room.grant?.controllerId === controllerId) return;
                    const nickname = typeof message.nickname === "string" ? message.nickname.trim() : "";
                    if (!nickname || nickname.length > 20 || !room.host ||
                        room.host.readyState !== WebSocket.OPEN || viewer.state !== "ready") {
                        send(room, socket, { type: "request_rejected", reason:
                            !nickname || nickname.length > 20 ? "invalid_nickname" :
                            viewer.state !== "ready" ? "video_not_ready" : "host_disconnected" });
                        return;
                    }
                    const entry = { controllerId, requestId: randomUUID(), nickname, requestedAt: now };
                    room.queue.push(entry);
                    send(room, socket, { type: "request_received", ...ids(entry) });
                    publishQueue(room);
                    updateOffer(room, now);
                    return;
                }
                if (message.type === "video_answer") {
                    if (!currentVideo(message)) return;
                    if (!validSdp(message.sdp)) { socket.close(1008, "Invalid video answer"); return; }
                    if (viewer.state !== "offered") return;
                    viewer.state = "answered";
                    send(room, room.host, { type: "video_answer", viewerId: viewer.viewerId,
                        videoId: viewer.videoId, sdp: message.sdp });
                    return;
                }
                if (message.type === "video_ready") {
                    // The browser sends this once a frame of this attempt reached its compositor.
                    if (!currentVideo(message) || viewer.state !== "answered") return;
                    viewer.state = "ready";
                    viewer.lastVideoAt = now;
                    send(room, room.host, { type: "video_ready", viewerId: viewer.viewerId, videoId: viewer.videoId });
                    updateOffer(room, now);
                    return;
                }
                if (message.type === "video_alive") {
                    if (!currentVideo(message) || viewer.state !== "ready") return;
                    viewer.lastVideoAt = now;
                    // Only the player's video matters to the host (it stops play when it freezes).
                    if (room.grant?.controllerId === controllerId && room.grant.startAt !== null &&
                        !send(room, room.host, { type: "video_alive", ...ids(room.grant),
                            viewerId: viewer.viewerId, videoId: viewer.videoId }))
                        revoke(room, "connection_lost");
                    return;
                }
                if (message.type === "video_failed") {
                    if (!currentVideo(message)) return;
                    const reason = typeof message.reason === "string" ? message.reason : "";
                    if (reason.length > 100) { socket.close(1008, "Invalid video failure"); return; }
                    viewer.state = "failed";
                    send(room, room.host, { type: "video_failed", viewerId: viewer.viewerId, videoId: viewer.videoId, reason });
                    // Watching guests only lose their picture; the player also loses control (V6).
                    if (room.grant?.controllerId === controllerId) revoke(room, "video_failed");
                    return;
                }
                if (message.type === "video_retry") {
                    if (now - viewer.retryAt < retryInterval) return;
                    viewer.retryAt = now;
                    send(room, room.host, { type: "video_retry", viewerId: viewer.viewerId });
                    return;
                }
                if (message.type === "play_ready") {
                    // The page has focus and cleared its keys; the video already plays: count down.
                    if (!ownsGrant(message) || room.grant.active || room.grant.transitioning ||
                        room.grant.startAt !== null || !videoFresh(viewer, now)) return;
                    room.grant.startAt = now + startDelay;
                    const notification = { type: "countdown_started", ...ids(room.grant), countdownMs: startDelay };
                    if (!send(room, socket, notification) || !send(room, room.host, notification))
                        revoke(room, "connection_lost");
                    return;
                }
                if (message.type === "approve_request") {
                    // The web runner approves the request offered to them; the host carries it out.
                    const target = message.targetRequestId;
                    const offer = room.offer;
                    if (typeof target !== "string" || target.length > 64 || !ownsGrant(message) ||
                        !room.grant.active || !offer || offer.runner !== controllerId || offer.requestId !== target) return;
                    room.offer = null;
                    room.pendingHandover = { controllerId: offer.controllerId, requestId: offer.requestId, at: now };
                    send(room, socket, { type: "offer_cleared", targetRequestId: offer.requestId, reason: "approved" });
                    send(room, room.host, { type: "runner_approved", controllerId: offer.controllerId,
                        requestId: offer.requestId, nickname: offer.nickname });
                    return;
                }
                if (message.type === "release_control") {
                    const entry = room.queue[queueIndex(room, controllerId)];
                    if (matches(message, entry)) dropRequest(room, controllerId, "controller_stopped");
                    if (ownsGrant(message)) revoke(room, "controller_stopped");
                    updateOffer(room, now);
                    return;
                }
                if (message.type !== "input") { socket.close(1008, "Invalid controller message"); return; }
                if (!ownsGrant(message) || !room.grant.active) return;
                const jump = message.jump ?? 0;
                const look = message.look ?? 0;
                const lookY = message.lookY ?? 0;
                if (!Number.isSafeInteger(message.sequence) || message.sequence < 0 ||
                    !Number.isFinite(message.x) || !Number.isFinite(message.y) ||
                    Math.abs(message.x) > 1 || Math.abs(message.y) > 1 ||
                    !Number.isSafeInteger(jump) || jump < 0 || jump > 1000000 ||
                    (message.interact !== undefined && typeof message.interact !== "boolean") ||
                    (message.journal !== undefined && typeof message.journal !== "boolean") ||
                    !Number.isFinite(look) || Math.abs(look) > 1 ||
                    !Number.isFinite(lookY) || Math.abs(lookY) > 1) {
                    revoke(room, "invalid_input");
                    socket.close(1008, "Invalid input");
                    return;
                }
                if (message.sequence <= room.grant.lastSequence) return;
                room.grant.lastSequence = message.sequence;
                room.grant.lastInputAt = now;
                if (!send(room, room.host, { type: "input", ...ids(room.grant),
                    sequence: message.sequence, x: message.x, y: message.y, jump, look, lookY,
                    ...(message.interact === undefined ? {} : { interact: message.interact }),
                    ...(message.journal === undefined ? {} : { journal: message.journal }) })) revoke(room, "host_disconnected");
            });
            socket.on("close", () => {
                if (room.closed || room.participants.get(controllerId) !== socket) return;
                room.participants.delete(controllerId);
                room.viewers.delete(controllerId);
                send(room, room.host, { type: "viewer_left", viewerId: viewer.viewerId });
                // Only this participant's own request or grant ends; the others stay connected.
                dropRequest(room, controllerId, "controller_disconnected", false);
                if (room.grant?.controllerId === controllerId) revoke(room, "controller_disconnected");
                updateOffer(room, performance.now());
                notifyParticipants(room);
                log(`[room ${room.id}] participant left (${room.participants.size})`);
            });
        });
    });

    // A game player: the first message must be player_hello with a live room's code (C).
    function acceptPlayer(socket, request) {
        const address = clientAddress(request);
        const authTimer = setTimeout(() => socket.close(1008, "Authentication timeout"), authTimeout);
        authTimer.unref();
        socket.once("close", () => clearTimeout(authTimer));
        socket.once("message", (data, binary) => {
            clearTimeout(authTimer);
            let hello;
            try {
                if (binary) throw new Error();
                hello = JSON.parse(data.toString());
                if (!hello || typeof hello !== "object" || Array.isArray(hello) || hello.type !== "player_hello")
                    throw new Error();
            } catch {
                socket.close(1008, "Invalid player hello");
                return;
            }
            const fail = reason => {
                sendRaw(socket, { type: "join_failed", reason });
                socket.close(1008, reason);
            };
            if (hello.protocolVersion !== PROTOCOL) { fail("protocol_mismatch"); return; }
            const now = performance.now();
            if (recentFailures(address, now).length >= joinFailuresPerMinute) { fail("rate_limited"); return; }
            if (!validNickname(hello.nickname) || !validBuild(hello.gameBuild)) { fail("invalid"); return; }
            const code = typeof hello.roomCode === "string" ? hello.roomCode.toUpperCase() : "";
            const room = ROOM_CODE.test(code) ? roomsByCode.get(code) : null;
            if (!room || room.closed || !isOpen(room.host)) {
                joinFailures.set(address, [...recentFailures(address, now), now]);
                fail("no_room");
                return;
            }
            if (seatsTaken(room) >= maxParticipants) { fail("room_full"); return; }
            let playerId;
            do { playerId = randomUUID(); } while (room.players.has(playerId));
            const nickname = hello.nickname.trim();
            const player = { socket, nickname, gameBuild: hello.gameBuild, limit: gameLimiter() };
            room.players.set(playerId, player);
            send(room, socket, { type: "player_welcome", playerId });
            send(room, room.host, { type: "player_joined", playerId, nickname, gameBuild: hello.gameBuild });
            log(`[room ${room.id}] game player joined (${seatsTaken(room)})`);
            socket.on("message", (raw, isBinary) => {
                if (room.closed || room.players.get(playerId) !== player) return;
                const message = parse(socket, raw, isBinary, room);
                if (!message) return;
                // Web-only messages (requests, video, input) mean nothing from a game player.
                if (message.type !== "game_msg") return;
                const envelope = gameEnvelope(message);
                if (!envelope || message.to !== "host") { socket.close(1008, "Invalid game message"); return; }
                const verdict = player.limit(envelope.cls);
                if (verdict === "close") {
                    socket.closeReason = "rate_limited";
                    socket.close(1008, "rate_limited");
                    return;
                }
                if (verdict === "drop") return;
                deliverGame(room, room.host, playerId, envelope);
            });
            socket.on("close", () => {
                if (room.closed || room.players.get(playerId) !== player) return;
                room.players.delete(playerId);
                send(room, room.host, { type: "player_left", playerId, reason: socket.closeReason || "left" });
                // Their request ends; their turn goes back to the host (R7).
                dropRequest(room, playerId, "controller_disconnected", false);
                if (room.grant?.controllerId === playerId) revoke(room, "controller_disconnected");
                updateOffer(room, performance.now());
                log(`[room ${room.id}] game player left (${seatsTaken(room)})`);
            });
        });
    }

    const timer = setInterval(() => {
        const now = performance.now();
        for (const room of rooms.values()) {
            if (room.grant && room.grant.transitioning &&
                now - room.grant.transitionAt >= transitionTimeout) revoke(room, "transition_timeout");
            if (room.grant && !room.grant.transitioning && !room.grant.active && room.grant.startAt === null &&
                now - room.grant.approvedAt >= readyTimeout) revoke(room, "ready_timeout");
            // The player's video must keep arriving from the countdown on.
            if (room.grant && !playerRecord(room.grant) && room.grant.startAt !== null && !videoFresh(grantViewer(room), now))
                revoke(room, "video_timeout");
            // Revocation removes the grant, so a cancelled countdown cannot restart it.
            if (room.grant && !room.grant.active && room.grant.startAt !== null && now >= room.grant.startAt) {
                room.grant.active = true;
                room.grant.lastInputAt = now;
                const notification = { type: "control_started", ...ids(room.grant) };
                if (!send(room, room.host, notification) ||
                    !send(room, participant(room, room.grant.controllerId), notification))
                    revoke(room, "connection_lost");
            }
            // A game player's PC runs the turn itself: no web input stream to time out.
            if (room.grant && room.grant.active && !playerRecord(room.grant) && now - room.grant.lastInputAt >= inputTimeout)
                revoke(room, "input_timeout");
            updateOffer(room, now);
        }
    }, 50);
    timer.unref();
    const heartbeat = setInterval(() => {
        for (const socket of wss.clients) {
            if (socket.readyState !== WebSocket.OPEN) continue;
            if (!socket.alive) { socket.terminate(); continue; }
            socket.alive = false;
            socket.ping();
        }
    }, heartbeatMs);
    heartbeat.unref();
    server.on("close", () => { clearInterval(timer); clearInterval(heartbeat); });
    server.on("error", error => log(`Server error: ${error.message}`));
    return { server, wss, origin };
}

if (require.main === module) {
    try {
        const config = readServerConfig();
        const allowPlaytestHosting = process.env.NAWABA_PLAYTEST_HOSTING === "1";
        const app = createApplication({ hostKey: config.hostKey, publicOrigin: config.publicOrigin,
            iceServers: config.iceServers, trustProxy: config.trustProxy,
            allowPlaytestHosting });
        const relay = config.iceServers && config.iceServers.some(s => s.urls.some(u => !u.startsWith("stun:")));
        console.log(`[NaWaBa] ICE: ${relay ? "STUN + TURN relay configured" : "STUN only (no TURN relay)"}`);
        app.server.listen(config.port, config.listenHost, () => {
            console.log(`[playtest-host] hosting ${allowPlaytestHosting ? "enabled" : "disabled"}`);
            console.log(`[server] listening on ${config.listenHost}:${config.port} (protocol 11)`);
            console.log("Guest status notifications enabled for supported Unity clients.");
            console.log("Each host creates a room. Copy its invite from the Unity multiplayer lobby.");
        });
    } catch (error) {
        console.error("Cannot start:", error.message);
        process.exitCode = 1;
    }
}
module.exports = { createApplication };
