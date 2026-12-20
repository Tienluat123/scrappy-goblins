-- Scrappy Goblins — Nakama Lobby & Matchmaking RPCs (BE-003 / MOD-21)
-- Compatible with Nakama Server 3.37.0 Lua runtime.

local nk = require("nakama")

local CODE_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
local DEFAULT_ARENA = "Arena_Desert"
local VALID_ARENAS = {
    Arena_Desert = true,
    Arena_Sea = true,
    Arena_Volcano = true
}
local ARENA_LIST = { "Arena_Desert", "Arena_Sea", "Arena_Volcano" }

local function pick_random_arena()
    return ARENA_LIST[math.random(1, #ARENA_LIST)]
end

local function normalize_format(raw)
    if raw == "TwoVsTwo" or raw == "2v2" then
        return "TwoVsTwo"
    end
    if raw == "OneVsOne" or raw == "1v1" then
        return "OneVsOne"
    end
    return nil
end

local function capacity_of(format)
    if format == "TwoVsTwo" then
        return 4
    end
    return 2
end

local function normalize_code(raw)
    if type(raw) ~= "string" then
        return nil
    end
    local cleaned = raw:upper():gsub("[^A-Z0-9]", "")
    if #cleaned ~= 6 then
        return nil
    end
    return cleaned
end

local function decode_label(match)
    if not match or type(match.label) ~= "string" or match.label == "" then
        return nil
    end
    local ok, label = pcall(nk.json_decode, match.label)
    if not ok or type(label) ~= "table" or label.kind ~= "lobby" then
        return nil
    end
    return label
end

local function list_lobby_matches(min_size)
    local ok, matches = pcall(nk.match_list, 100, true, nil, min_size or 0, nil, nil)
    if not ok or type(matches) ~= "table" then
        return nil
    end
    return matches
end

local function collect_existing_codes()
    local used = {}
    local matches = list_lobby_matches(0)
    if matches then
        for _, m in ipairs(matches) do
            local label = decode_label(m)
            if label and type(label.code) == "string" then
                used[label.code] = true
            end
        end
    end
    return used
end

local function generate_unique_code(used_codes)
    local len = #CODE_ALPHABET
    for _ = 1, 32 do
        local chars = {}
        local uuid = nk.uuid_v4():gsub("-", "")
        for i = 1, 6 do
            local byte_val = tonumber(uuid:sub((i - 1) * 2 + 1, i * 2), 16) or i
            local idx = (byte_val % len) + 1
            chars[i] = CODE_ALPHABET:sub(idx, idx)
        end
        local candidate = table.concat(chars)
        if not used_codes[candidate] then
            return candidate
        end
    end
    return nk.uuid_v4():upper():gsub("[^A-Z0-9]", ""):sub(1, 6)
end

local function require_user(context)
    if not context or not context.user_id or context.user_id == "" then
        return nil
    end
    return context.user_id
end

local function decode_payload(payload)
    if type(payload) ~= "string" or payload == "" then
        return {}
    end
    local ok, decoded = pcall(nk.json_decode, payload)
    if ok and type(decoded) == "table" then
        return decoded
    end
    return nil
end

local function is_valid_ipv4(addr)
    if type(addr) ~= "string" then
        return false
    end
    local a, b, c, d = addr:match("^(%d+)%.(%d+)%.(%d+)%.(%d+)$")
    if not a then
        return false
    end
    local octets = { tonumber(a), tonumber(b), tonumber(c), tonumber(d) }
    for _, o in ipairs(octets) do
        if not o or o < 0 or o > 255 then
            return false
        end
    end
    return true
end

local function list_public_rooms()
    local ok, objects = pcall(nk.storage_list, nil, "lobby_public", 100, nil)
    if not ok or type(objects) ~= "table" then
        return nil
    end

    local rooms = {}
    for _, obj in ipairs(objects) do
        local v = obj and obj.value
        if type(v) == "table" and type(v.lobbyId) == "string" and v.lobbyId ~= "" then
            rooms[#rooms + 1] = {
                lobbyId = v.lobbyId,
                code = v.code or "",
                hostName = v.hostName or "Goblin",
                hostCharacterId = v.hostCharacterId or "",
                format = v.format or "OneVsOne",
                arenaId = v.arenaId or DEFAULT_ARENA,
                isPublic = true,
                memberCount = tonumber(v.memberCount) or 0
            }
        end
    end
    return rooms
end

local function rpc_lobby_list_public(context, payload)
    if not require_user(context) then
        return nk.json_encode({ error = "NotSignedIn", rooms = {} })
    end

    local rooms = list_public_rooms()
    if not rooms then
        return nk.json_encode({ error = "Unavailable", rooms = {} })
    end

    return nk.json_encode({ error = "None", rooms = rooms })
end

local function rpc_lobby_create(context, payload)
    if not require_user(context) then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local req = decode_payload(payload)
    if not req then
        return nk.json_encode({ error = "Unavailable" })
    end

    local format = normalize_format(req.format or "OneVsOne")
    if not format then
        return nk.json_encode({ error = "Unavailable" })
    end
    local arena_id = req.arenaId or DEFAULT_ARENA
    if not VALID_ARENAS[arena_id] then
        return nk.json_encode({ error = "Unavailable" })
    end
    local is_public = req.isPublic == true

    local code = generate_unique_code(collect_existing_codes())
    local ok, match_id = pcall(nk.match_create, "lobby_room", {
        code = code,
        format = format,
        arenaId = arena_id,
        isPublic = is_public
    })
    if not ok or not match_id then
        return nk.json_encode({ error = "Unavailable" })
    end

    return nk.json_encode({
        error = "None",
        lobbyId = match_id,
        code = code
    })
end

local function rpc_lobby_find_by_code(context, payload)
    local user_id = require_user(context)
    if not user_id then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local req = decode_payload(payload)
    local code = req and normalize_code(req.code) or nil
    if not code then
        return nk.json_encode({ error = "NotFound" })
    end

    -- Strongly consistent storage lookup avoids Bleve match-label indexing lag right after room creation.
    local ok_read, objs = pcall(nk.storage_read, {
        { collection = "lobby_codes", key = code }
    })
    if ok_read and objs and #objs > 0 and type(objs[1].value) == "table" and type(objs[1].value.lobbyId) == "string" then
        local target_id = objs[1].value.lobbyId
        local ok_sig, sig_raw = pcall(nk.match_signal, target_id, nk.json_encode({ action = "get_summary", userId = user_id }))
        if ok_sig and type(sig_raw) == "string" and sig_raw ~= "" then
            local ok_dec, summary = pcall(nk.json_decode, sig_raw)
            if ok_dec and type(summary) == "table" and summary.error == "None" then
                if summary.status ~= "Open" then
                    return nk.json_encode({ error = "NotFound" })
                end
                local cap = tonumber(summary.capacity) or 2
                local count = tonumber(summary.memberCount) or 0
                if count >= cap then
                    return nk.json_encode({ error = "Full" })
                end
                return nk.json_encode({
                    error = "None",
                    lobbyId = target_id
                })
            end
        else
            pcall(nk.storage_delete, { { collection = "lobby_codes", key = code } })
        end
    end

    local matches = list_lobby_matches(0)
    if not matches then
        return nk.json_encode({ error = "Unavailable" })
    end

    for _, m in ipairs(matches) do
        local label = decode_label(m)
        if label and label.code == code then
            if label.status ~= "Open" then
                return nk.json_encode({ error = "NotFound" })
            end
            local cap = tonumber(label.capacity) or capacity_of(label.format)
            local count = tonumber(label.memberCount) or tonumber(m.size) or 0
            if count >= cap then
                return nk.json_encode({ error = "Full" })
            end
            return nk.json_encode({
                error = "None",
                lobbyId = m.match_id
            })
        end
    end

    return nk.json_encode({ error = "NotFound" })
end

local function rpc_lobby_quick_match(context, payload)
    if not require_user(context) then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local req = decode_payload(payload)
    if not req then
        return nk.json_encode({ error = "Unavailable" })
    end

    local format = normalize_format(req.format or "OneVsOne")
    if not format then
        return nk.json_encode({ error = "Unavailable" })
    end
    local arena_id = req.arenaId
    if not VALID_ARENAS[arena_id] then
        arena_id = pick_random_arena()
    end

    local rooms = list_public_rooms()
    if rooms then
        local cap = capacity_of(format)
        for _, r in ipairs(rooms) do
            if r.format == format and r.memberCount < cap then
                return nk.json_encode({
                    error = "None",
                    lobbyId = r.lobbyId,
                    created = false
                })
            end
        end
    end

    local code = generate_unique_code(collect_existing_codes())
    local ok, match_id = pcall(nk.match_create, "lobby_room", {
        code = code,
        format = format,
        arenaId = arena_id,
        isPublic = true
    })
    if not ok or not match_id then
        return nk.json_encode({ error = "Unavailable" })
    end

    return nk.json_encode({
        error = "None",
        lobbyId = match_id,
        code = code,
        created = true
    })
end

local function rpc_lobby_action(context, payload)
    local user_id = require_user(context)
    if not user_id then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local req = decode_payload(payload)
    if not req or type(req.lobbyId) ~= "string" or req.lobbyId == "" or type(req.action) ~= "string" then
        return nk.json_encode({ error = "NotFound" })
    end

    -- Never trust client-supplied userId; always inject the authenticated caller.
    req.userId = user_id

    local ok, response = pcall(nk.match_signal, req.lobbyId, nk.json_encode(req))
    if not ok or type(response) ~= "string" or response == "" then
        return nk.json_encode({ error = "NotFound" })
    end
    return response
end

local function rpc_server_register(context, payload)
    -- Server-to-server HTTP key only; reject authenticated client calls.
    if context and context.user_id and context.user_id ~= "" then
        error("Forbidden: server_register is restricted to trusted server instances.")
    end

    local req = decode_payload(payload)
    if not req or not is_valid_ipv4(req.address) then
        return nk.json_encode({ error = "InvalidAddress" })
    end

    local port = tonumber(req.port)
    if not port or port < 1 or port > 65535 or math.floor(port) ~= port then
        return nk.json_encode({ error = "InvalidPort" })
    end

    local protocol = type(req.protocol) == "string" and req.protocol:match("%S") ~= nil and req.protocol or "SG-NET-001"
    nk.storage_write({
        {
            collection = "server_registry",
            key = "default",
            value = {
                address = req.address,
                port = port,
                protocol = protocol,
                updatedAt = os.time()
            },
            permission_read = 0,
            permission_write = 0
        }
    })

    return nk.json_encode({ error = "None" })
end

local function on_matchmaker_matched(context, matched_users)
    local format = (#matched_users <= 2) and "OneVsOne" or "TwoVsTwo"
    if matched_users and #matched_users > 0 and type(matched_users[1].properties) == "table" then
        local requested = normalize_format(matched_users[1].properties["format"])
        if requested then
            format = requested
        end
    end

    local code = generate_unique_code(collect_existing_codes())
    local match_id = nk.match_create("lobby_room", {
        code = code,
        format = format,
        arenaId = pick_random_arena(),
        isPublic = false
    })
    return match_id
end

nk.register_rpc(rpc_lobby_list_public, "lobby_list_public")
nk.register_rpc(rpc_lobby_create, "lobby_create")
nk.register_rpc(rpc_lobby_find_by_code, "lobby_find_by_code")
nk.register_rpc(rpc_lobby_quick_match, "lobby_quick_match")
nk.register_rpc(rpc_lobby_action, "lobby_action")
nk.register_rpc(rpc_server_register, "server_register")
nk.register_matchmaker_matched(on_matchmaker_matched)
