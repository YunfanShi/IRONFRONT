// Unity rooms intentionally have their own protocol and never enter the browser Battle.
const crypto = require('node:crypto');
const { WebSocketServer, WebSocket } = require('ws');

const PROTOCOL = 'unity-3';
const MAX_PLAYERS = 8;
const RESUME_MS = 30000;
const ROOM_IDLE_MS = 600000;
const SEND_BUFFER_LIMIT = 1024 * 1024;
const allowedTickets = new Set([100,300,500,800]);
const finite = value => typeof value === 'number' && Number.isFinite(value);
const clamp = (value, low, high) => Math.max(low, Math.min(high, value));
const cleanName = value => {
    const cleaned = [...String(value || '').trim().replace(/[\p{Cc}\p{Cf}]/gu, '')].slice(0, 20).join('');
    return cleaned || 'Player';
};

// Standings are read-only host data, carried with the same authorized world
// snapshot. Older hosts can omit this optional field.
function cleanScoreboard(value) {
    if (!value || value.version !== 1 || !Array.isArray(value.rows) || value.rows.length > 64) return null;
    const ids=new Set(), rows=[];
    const integer=(number,max=2147483647)=>Number.isSafeInteger(number)&&number>=0&&number<=max;
    for (const row of value.rows) {
        if (!row || typeof row.actorId !== 'string' ||
            !/^(?:player:(?:local|\d{1,10})|bot:\d{1,10}|vehicle:\d{1,10})$/.test(row.actorId) || ids.has(row.actorId) ||
            typeof row.displayName !== 'string' || row.displayName.length>64 ||
            !integer(row.team,1) || !integer(row.stableOrder,1000000) ||
            !integer(row.kills) || !integer(row.assists) || !integer(row.vehicleAssists) ||
            !integer(row.vehiclesDestroyed) || !integer(row.totalEarned) ||
            typeof row.alive !== 'boolean' || typeof row.isHuman !== 'boolean' || typeof row.connected !== 'boolean') return null;
        ids.add(row.actorId);
        rows.push({actorId:row.actorId,displayName:row.displayName.replace(/[\p{Cc}\p{Cf}]/gu,''),
            team:row.team,stableOrder:row.stableOrder,kills:row.kills,assists:row.assists,
            vehicleAssists:row.vehicleAssists,vehiclesDestroyed:row.vehiclesDestroyed,totalEarned:row.totalEarned,
            alive:row.alive,isHuman:row.isHuman,connected:row.connected});
    }
    return {version:1,rows};
}

function cleanGroundHits(value) {
    if (!Array.isArray(value) || value.length > 24) return null;
    const hits = [];
    for (const hit of value) {
        if (!hit || !Number.isSafeInteger(hit.seq) || hit.seq <= 0 || hit.seq > 2147483647 ||
            !Number.isInteger(hit.finish) || hit.finish < 0 || hit.finish > 10 ||
            !finite(hit.size) || hit.size <= 0 || hit.size > 2 ||
            !finite(hit.age) || hit.age < 0 || hit.age > .34 ||
            !finite(hit.seed) || hit.seed < 0 || hit.seed > 1 || !hit.point || !hit.turn) continue;
        const {x,y,z} = hit.point, q = hit.turn;
        if (![x,y,z].every(v => finite(v) && Math.abs(v) < 2048) ||
            ![q.x,q.y,q.z,q.w].every(finite) || Math.abs(Math.hypot(q.x,q.y,q.z,q.w)-1) > .01) continue;
        hits.push({seq:hit.seq,finish:hit.finish,size:hit.size,seed:hit.seed,age:hit.age,
            point:{x,y,z}, turn:{x:q.x,y:q.y,z:q.z,w:q.w}});
    }
    return hits.length ? hits : null;
}

function createUnityRooms(server) {
    const rooms = new Map();
    const wss = new WebSocketServer({ noServer: true, maxPayload: 65536 });

    function send(ws, message) {
        if (ws.readyState === WebSocket.OPEN && ws.bufferedAmount < SEND_BUFFER_LIMIT)
            ws.send(JSON.stringify(message));
    }
    function members(room) {
        return [...room.clients.values(), ...room.reservations.values()];
    }
    function roster(room) {
        return members(room).map(c => ({ id:c.id, name:c.name, host:c.host, ready:c.ready,
            team:c.team, connected:room.clients.has(c.ws) }));
    }
    function state(room) {
        return { type:'room', code:room.code, protocol:PROTOCOL, phase:room.phase,
            paused:room.paused, countdown:room.phase === 'countdown' && !room.paused ? Math.max(0, (room.countdownAt-Date.now())/1000) : 0,
            roster:roster(room), settings:room.settings };
    }
    function broadcast(room, message) {
        for (const ws of room.clients.keys()) send(ws, message);
    }
    function broadcastState(room) { broadcast(room, state(room)); }
    function closeRoom(room, reason) {
        rooms.delete(room.code);
        room.closed=true;
        for (const [ws,c] of room.clients) { c.leaving=true; ws.close(1001,reason); }
    }
    function json(res, status, value) {
        res.writeHead(status, { 'Content-Type':'application/json; charset=utf-8' });
        res.end(JSON.stringify(value));
    }
    function handleHttp(req, res) {
        const url = new URL(req.url, 'http://localhost');
        const match = /^\/api\/unity\/rooms(?:\/([A-Fa-f0-9]{6}))?\/?$/.exec(url.pathname);
        if (!match) return false;
        if (!match[1] && req.method === 'POST') {
            let size = 0, body = '';
            req.on('data', chunk => {
                size += chunk.length;
                if (size > 8192) { json(res, 413, { error:'Configuration too large' }); req.destroy(); }
                else body += chunk;
            });
            req.on('end', () => {
                if (res.writableEnded) return;
                let options;
                try { options = body ? JSON.parse(body) : {}; }
                catch { return json(res, 400, { error:'Invalid configuration' }); }
                if (!options || typeof options !== 'object' || Array.isArray(options))
                    return json(res, 400, { error:'Invalid configuration' });
                if (options.tickets !== undefined && !allowedTickets.has(options.tickets) ||
                    options.botCount !== undefined && options.botCount !== 8)
                    return json(res, 400, { error:'Unsupported Unity match settings' });
                if (rooms.size >= 12) return json(res, 503, { error:'Room limit' });
                let code;
                do { code = crypto.randomBytes(3).toString('hex').toUpperCase(); } while (rooms.has(code));
                const room = { code, hostToken:crypto.randomBytes(24).toString('hex'), hostEverJoined:false,
                    phase:'preparation', paused:false, countdownAt:0, lastTick:-1, lastSnapshotAt:0, clients:new Map(), reservations:new Map(),
                    settings:{ tickets:options.tickets ?? 100, botCount:8 },
                    created:Date.now(), emptyAt:0 };
                rooms.set(code, room);
                return json(res, 200, { code, hostToken:room.hostToken, protocol:PROTOCOL, maxPlayers:MAX_PLAYERS });
            });
            return true;
        }
        if (match[1] && req.method === 'GET') {
            const room = rooms.get(match[1].toUpperCase());
            if (!room) return json(res, 404, { error:'Room not found' }), true;
            if (room.phase === 'countdown') return json(res, 409, { error:'Room is counting down' }), true;
            return json(res, 200, { code:room.code, protocol:PROTOCOL, phase:room.phase,
                paused:room.paused, players:room.clients.size, maxPlayers:MAX_PLAYERS,
                roster:roster(room), settings:room.settings }), true;
        }
        json(res, 405, { error:'Method not allowed' });
        return true;
    }
    function handleUpgrade(req, socket, head) {
        const url = new URL(req.url, 'http://localhost');
        if (url.pathname !== '/unity') return false;
        wss.handleUpgrade(req, socket, head, ws => wss.emit('connection', ws, req));
        return true;
    }
    function reject(ws, reason) { ws.close(1008, reason); }
    function hostOnly(c, ws) {
        if (c.host) return true;
        send(ws, { type:'error', code:'host_only' });
        return false;
    }
    function onMessage(room, c, ws, data) {
        const now = Date.now();
        if (now-c.windowAt >= 1000) { c.windowAt=now; c.messages=0; }
        if (++c.messages > 90) return ws.close(1008, 'Message rate exceeded');
        let m;
        try { m=JSON.parse(data); } catch { return; }
        if (!m || typeof m !== 'object' || Array.isArray(m)) return;
        switch (m.type) {
            case 'leave':
                c.leaving=true;
                if (c.host) closeRoom(room,'Host left');
                else ws.close(4000,'Left room');
                return;
            case 'ready':
                if (room.phase !== 'preparation' || room.paused || typeof m.ready !== 'boolean') return;
                c.ready=m.ready; broadcastState(room); return;
            case 'team': {
                if (room.phase !== 'preparation' || room.paused || !['blue','red'].includes(m.team)) return;
                const targetId=m.targetId===undefined || m.targetId===-1 ? c.id : m.targetId;
                if (targetId !== c.id && !hostOnly(c, ws)) return;
                const target=members(room).find(o=>o.id===targetId);
                if (!target) return;
                target.team=m.team; target.ready=false; broadcastState(room); return;
            }
            case 'settings':
                if (!hostOnly(c, ws) || room.phase !== 'preparation' || room.paused) return;
                if (m.tickets !== undefined && !allowedTickets.has(m.tickets) || m.botCount !== undefined && m.botCount !== 8) {
                    send(ws,{type:'error',code:'unsupported_settings'}); return;
                }
                if (m.tickets !== undefined && m.tickets !== room.settings.tickets) {
                    room.settings.tickets=m.tickets;
                    for (const member of members(room)) member.ready=false;
                }
                broadcastState(room); return;
            case 'start':
                if (!hostOnly(c, ws) || room.phase !== 'preparation' || room.paused) return;
                if (members(room).length === 0 || members(room).some(member=>!member.ready || !room.clients.has(member.ws))) {
                    send(ws, { type:'error', code:'not_ready' }); return;
                }
                room.phase='countdown'; room.countdownAt=now+3000; broadcastState(room); return;
            case 'kick': {
                if (!hostOnly(c, ws) || !Number.isInteger(m.targetId) || m.targetId===c.id) return;
                const target=members(room).find(member=>member.id===m.targetId);
                if (!target) return;
                target.kicked=true;
                room.reservations.delete(target.resumeToken);
                if (target.ws && room.clients.has(target.ws)) {
                    room.clients.delete(target.ws);
                    target.ws.close(4003, 'Kicked by host');
                }
                if (room.phase === 'countdown') { room.phase='preparation'; room.countdownAt=0; }
                broadcastState(room); return;
            }
            case 'input': {
                if (room.phase !== 'battle' || room.paused || c.host || !Number.isSafeInteger(m.seq) || m.seq <= c.lastSeq) return;
                // The Unity host applies each accepted input for 0.05 s. At most 20/s
                // prevents a guest from accelerating its simulation with packet spam.
                if (now-c.lastInputAt < 50 || !finite(m.forward) || !finite(m.side) || !finite(m.yaw) || !finite(m.pitch)) return;
                c.lastSeq=m.seq; c.lastInputAt=now;
                const host=[...room.clients.values()].find(member=>member.host);
                if (host) send(host.ws, { type:'peerInput', id:c.id, input:{ seq:c.lastSeq,
                    forward:clamp(m.forward,-1,1), side:clamp(m.side,-1,1), yaw:clamp(m.yaw,-3600,3600),
                    pitch:clamp(m.pitch,-89,89), sprint:m.sprint===true,
                    lean:m.lean===-1 || m.lean===1 ? m.lean : 0,
                    climb:m.climb===-1 || m.climb===1 ? m.climb : 0, brake:m.brake===true,
                    slide:m.slide===true, aim:m.aim===true, crouch:m.crouch===true, prone:m.prone===true,
                    fire:m.fire===true, callRescue:m.callRescue===true,
                    giveUp:m.giveUp===true } });
                return;
            }
            case 'deploy': {
                if (room.phase !== 'battle' || room.paused || c.host ||
                    typeof m.location !== 'string' ||
                    !/^(BASE|BEACON|SQUAD|MARK|CLEAR|EXIT|GADGET|THROW|PRIMARY|SECONDARY|WITHDRAW|[A-E]|(?:ALLY|RALLY|SQUAD)-[0-9]{1,3}|VEHICLE-[0-9]{1,2}-[0-3])$/.test(m.location) ||
                    m.location.length>20) return;
                const category={SQUAD:'squad',MARK:'mark',CLEAR:'mark',PRIMARY:'weapon',SECONDARY:'weapon',
                    THROW:'throw',GADGET:'gadget',EXIT:'exit',WITHDRAW:'withdraw'}[m.location] || 'spawn';
                c.orders ??= Object.create(null);
                if (now-(c.orders[category]||0)<200) return;
                c.orders[category]=now;
                const host=[...room.clients.values()].find(member=>member.host);
                if (!host) return;
                const request={type:'peerDeploy',id:c.id,location:m.location};
                if (m.location==='MARK') {
                    if (!finite(m.x) || !finite(m.z)) return;
                    request.x=clamp(m.x,-424,424); request.z=clamp(m.z,-424,424);
                }
                if (m.location==='SQUAD' && Number.isInteger(m.squad)) request.squad=clamp(m.squad,0,31);
                if (m.kit && typeof m.kit==='object') {
                    const slot=(value,max)=>Number.isInteger(value)&&value>=0&&value<=max ? value : 0;
                    const a=m.kit.carbine||{};
                    request.kit={role:slot(m.kit.role,3),primary:slot(m.kit.primary,6),secondary:6,
                        throwable:slot(m.kit.throwable,1),carbine:{optic:slot(a.optic,1),grip:slot(a.grip,2),magazine:slot(a.magazine,2)}};
                }
                send(host.ws,request);
                return;
            }
            case 'downed': {
                if (room.phase !== 'battle' || room.paused || c.host ||
                    !['rescue','giveUp'].includes(m.action) ||
                    now-(c.lastDownedAt||0) < 200) return;
                c.lastDownedAt=now;
                const host=[...room.clients.values()].find(member=>member.host);
                if (host) send(host.ws,{type:'peerDowned',id:c.id,action:m.action});
                return;
            }
            case 'snapshot': {
                if (!hostOnly(c, ws) || room.phase !== 'battle' || room.paused) return;
                if (now-room.lastSnapshotAt < 20 || !Number.isSafeInteger(m.tick) || m.tick<=room.lastTick ||
                    !Array.isArray(m.players) || m.players.length>MAX_PLAYERS ||
                    !Array.isArray(m.bots) || m.bots.length>128 ||
                    !Array.isArray(m.vehicles) || m.vehicles.length>64 ||
                    !Array.isArray(m.points) || m.points.length>64 ||
                    !finite(m.blueTickets) || !finite(m.redTickets)) return;
                room.lastSnapshotAt=now; room.lastTick=m.tick;
                const snapshot={type:'snapshot',tick:m.tick,players:m.players,bots:m.bots,vehicles:m.vehicles,
                    points:m.points,blueTickets:clamp(m.blueTickets,0,100000),redTickets:clamp(m.redTickets,0,100000)};
                const scoreboard=cleanScoreboard(m.scoreboard);
                if (scoreboard) snapshot.scoreboard=scoreboard;
                const hits = cleanGroundHits(m.groundHits);
                if (hits) snapshot.groundHits = hits;
                for (const [peerWs, peer] of room.clients) {
                    if (peer.host) continue;
                    const own=snapshot.players.find(actor=>actor && actor.id===peer.id);
                    const players=snapshot.players.map(actor=>{
                        if (!actor?.operations || actor.id===peer.id) return actor;
                        const {deployChoices, ...visible}=actor;
                        if (actor.team!==peer.team || !own || actor.squad!==own.squad) {
                            visible.marked=false; visible.mx=0; visible.mz=0;
                            visible.beacon=false; visible.bx=0; visible.bz=0;
                        }
                        return visible;
                    });
                    send(peerWs,{...snapshot,players});
                }
                return;
            }
            default: return; // In particular, client supplied roles, room state, and peerInput are ignored.
        }
    }
    wss.on('connection', (ws, req) => {
        const url=new URL(req.url,'http://localhost');
        const room=rooms.get((url.searchParams.get('room')||'').toUpperCase());
        if (!room) return reject(ws,'Room unavailable');
        const resume=url.searchParams.get('resume')||'';
        const token=url.searchParams.get('token')||'';
        let c=resume ? room.reservations.get(resume) : null;
        if (resume && (!c || c.expires <= Date.now())) return reject(ws,'Session expired');
        const claimHost=!!token && !room.hostEverJoined && token===room.hostToken;
        if (token && resume || token && !claimHost || !c && (room.phase==='countdown' ||
            members(room).length >= (room.hostEverJoined || claimHost ? MAX_PLAYERS : MAX_PLAYERS-1)))
            return reject(ws,'Room unavailable or full');
        if (c) { room.reservations.delete(resume); c.ws=ws; c.expires=0; }
        else {
            const players=members(room);
            const id=Array.from({length:MAX_PLAYERS},(_,index)=>index+1).find(candidate=>!players.some(p=>p.id===candidate));
            c={ id, name:cleanName(url.searchParams.get('name')), host:claimHost,
                team:claimHost?'blue':players.filter(p=>p.team==='blue').length<=players.filter(p=>p.team==='red').length?'blue':'red',
                ready:false, ws, resumeToken:crypto.randomBytes(24).toString('hex'), lastSeq:-1,
                lastInputAt:0, lastSnapshotAt:0, windowAt:Date.now(), messages:0, kicked:false };
        }
        if (claimHost) { room.hostEverJoined=true; room.hostToken=null; }
        room.clients.set(ws,c);
        room.emptyAt=0;
        if (c.host) room.paused=false;
        send(ws,{type:'welcome',id:c.id,host:c.host,team:c.team,code:room.code,protocol:PROTOCOL,
            resumeToken:c.resumeToken,resumed:!!resume});
        broadcastState(room);
        ws.on('message', data=>onMessage(room,c,ws,data));
        ws.on('close',code=>{
            if (!room.clients.has(ws)) return;
            room.clients.delete(ws);
            if (room.closed) return;
            if (c.host && (c.leaving || code===4000)) { closeRoom(room,'Host left'); return; }
            if (!c.kicked && !c.leaving && code!==4000) { c.expires=Date.now()+RESUME_MS; room.reservations.set(c.resumeToken,c); }
            if (c.host) room.paused=true;
            if (room.phase==='countdown') { room.phase='preparation'; room.countdownAt=0; }
            if (!room.clients.size) room.emptyAt=Date.now();
            broadcastState(room);
        });
    });
    setInterval(()=>{
        const now=Date.now();
        for (const [code,room] of rooms) {
            let changed=false,hostExpired=false;
            for (const [token,c] of room.reservations) if (c.expires<=now) {
                room.reservations.delete(token); changed=true; if (c.host) hostExpired=true;
            }
            if (hostExpired) {
                for (const ws of room.clients.keys()) ws.close(1011,'Host session expired');
                rooms.delete(code); continue;
            }
            if (!room.paused && room.phase==='countdown' && now>=room.countdownAt) {
                room.phase='battle'; room.countdownAt=0; changed=true;
            }
            if (!room.clients.size && now-(room.emptyAt||room.created)>ROOM_IDLE_MS) {
                rooms.delete(code); continue;
            }
            if (changed) broadcastState(room);
        }
    },100).unref();
    return { handleHttp, handleUpgrade };
}

module.exports={ createUnityRooms };
