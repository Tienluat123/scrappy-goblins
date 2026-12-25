-- Scrappy Goblins — Authoritative Pre-Match Lobby Room (BE-003 / MOD-21)
-- Compatible with Nakama Server 3.37.0 Lua runtime.
-- State mutations are serialized through match_signal (called by lobby_action RPC)
-- and pushed to connected room members via broadcast_message.

local nk = require("nakama")

local OP_ROOM_STATE = 1
local OP_MATCH_ALLOCATED = 2

local DEFAULT_ARENA = "Arena_Desert"
local VALID_ARENAS = {
    Arena_Desert = true,
    Arena_Sea = true,
    Arena_Volcano = true
}

local DEFAULT_OWNED_HEROES = {
    tinkerer = true,
    bruiser = true
}

local ALL_HEROES = {
    tinkerer = true,
    bruiser = true,
    sneak = true,
    digger = true
}

local BOT_HEROES = { "tinkerer", "bruiser", "sneak", "digger" }

local BOT_DIFFICULTIES = {
    Easy = true,
    Normal = true,
    Hard = true
}

local TICK_RATE = 1
local EMPTY_CLOSE_TICKS = 15
local STARTING_CLOSE_TICKS = 30
local TICKET_TTL_SECONDS = 120

local M = {}

local function capacity_of(format)
    if format == "TwoVsTwo" then
        return 4
    end
    return 2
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

local function is_valid_code(code)
    return type(code) == "string" and #code == 6 and code:match("^[A-Z0-9]+$") ~= nil
end

local function base64url(input)
    local encoded = nk.base64_encode(input)
    encoded = encoded:gsub("+", "-"):gsub("/", "_"):gsub("=+$", "")
    return encoded
end

local function to_hex(raw)
    return (raw:gsub(".", function(c)
        return string.format("%02x", string.byte(c))
    end))
end

local function save_code_entry(code, match_id)
    if is_valid_code(code) then
        pcall(nk.storage_write, {
            {
                collection = "lobby_codes",
                key = code,
                value = { lobbyId = match_id },
                permission_read = 0,
                permission_write = 0
            }
        })
    end
end

local function delete_code_entry(code)
    if is_valid_code(code) then
        pcall(nk.storage_delete, {
            { collection = "lobby_codes", key = code }
        })
    end
end

local function delete_public_entry(match_id)
    if type(match_id) == "string" and match_id ~= "" then
        pcall(nk.storage_delete, {
            { collection = "lobby_public", key = match_id }
        })
    end
end

local function sync_public_entry(match_id, state)
    if state.isPublic and state.status == "Open" and #state.members > 0 then
        local host_name = "Goblin"
        local host_char = "tinkerer"
        for _, member in ipairs(state.members) do
            if member.userId == state.leaderUserId then
                host_name = member.displayName
                host_char = member.characterId
                break
            end
        end
        pcall(nk.storage_write, {
            {
                collection = "lobby_public",
                key = match_id,
                value = {
                    lobbyId = match_id,
                    code = state.code,
                    hostName = host_name,
                    hostCharacterId = host_char,
                    format = state.format,
                    arenaId = state.arenaId,
                    isPublic = true,
                    memberCount = #state.members
                },
                permission_read = 0,
                permission_write = 0
            }
        })
    else
        delete_public_entry(match_id)
    end
end

local function build_label(state)
    local host_name = "Goblin"
    local host_char = "tinkerer"
    for _, member in ipairs(state.members) do
        if member.userId == state.leaderUserId then
            host_name = member.displayName
            host_char = member.characterId
            break
        end
    end

    return nk.json_encode({
        kind = "lobby",
        code = state.code,
        visibility = state.isPublic and "public" or "private",
        status = state.status,
        format = state.format,
        arenaId = state.arenaId,
        capacity = capacity_of(state.format),
        memberCount = #state.members,
        hostName = host_name,
        hostCharacterId = host_char
    })
end

local function build_room_dto(match_id, state)
    local members_copy = {}
    for i, m in ipairs(state.members) do
        members_copy[i] = {
            userId = m.userId,
            displayName = m.displayName,
            characterId = m.characterId,
            team = m.team,
            isReady = m.isReady,
            botDifficulty = m.botDifficulty,
            skinId = m.skinId or "",
            hatId = m.hatId or "",
            gravestoneId = m.gravestoneId or ""
        }
    end

    return {
        lobbyId = match_id,
        code = state.code,
        leaderUserId = state.leaderUserId,
        format = state.format,
        arenaId = state.arenaId,
        isPublic = state.isPublic,
        status = state.status,
        revision = state.revision,
        memberCount = #members_copy,
        members = members_copy
    }
end

local function all_presences(state)
    local list = {}
    for _, p in pairs(state.presences) do
        list[#list + 1] = p
    end
    return list
end

local function presences_for_user(state, user_id)
    local list = {}
    for _, p in pairs(state.presences) do
        if p.user_id == user_id then
            list[#list + 1] = p
        end
    end
    return list
end

local function has_presence_for_user(state, user_id)
    for _, p in pairs(state.presences) do
        if p.user_id == user_id then
            return true
        end
    end
    return false
end

local function find_member(state, user_id)
    for i, m in ipairs(state.members) do
        if m.userId == user_id then
            return m, i
        end
    end
    return nil, nil
end

local function count_team(state, team)
    local n = 0
    for _, m in ipairs(state.members) do
        if m.team == team then
            n = n + 1
        end
    end
    return n
end

-- AI goblins sit in state.members like players, marked by botDifficulty. They have no account or presence.
local function count_humans(state)
    local n = 0
    for _, m in ipairs(state.members) do
        if not m.botDifficulty then
            n = n + 1
        end
    end
    return n
end

local function first_human(state)
    for _, m in ipairs(state.members) do
        if not m.botDifficulty then
            return m
        end
    end
    return nil
end

local function remove_last_bot(state)
    for i = #state.members, 1, -1 do
        if state.members[i].botDifficulty then
            table.remove(state.members, i)
            return true
        end
    end
    return false
end

local function add_bot(state, team, difficulty)
    local id = nk.uuid_v4()
    local roll = tonumber(id:sub(1, 2), 16) or 0
    state.members[#state.members + 1] = {
        userId = "bot-" .. id,
        displayName = "AI",
        characterId = BOT_HEROES[(roll % #BOT_HEROES) + 1],
        team = team,
        isReady = true,
        botDifficulty = difficulty
    }
end

-- "Team:hero:difficulty" per AI, comma separated: the whole ticket must fit the 1024-byte connection payload.
local function encode_bots(state)
    local parts = {}
    for _, m in ipairs(state.members) do
        if m.botDifficulty then
            parts[#parts + 1] = m.team .. ":" .. m.characterId .. ":" .. m.botDifficulty
        end
    end
    return table.concat(parts, ",")
end

local function rebalance_teams(state)
    local per_team = capacity_of(state.format) / 2
    for i, m in ipairs(state.members) do
        if i <= per_team then
            m.team = "TeamA"
        else
            m.team = "TeamB"
        end
    end
end

local function broadcast_room_state(dispatcher, match_id, state)
    local targets = all_presences(state)
    if #targets == 0 then
        return
    end
    local payload = nk.json_encode(build_room_dto(match_id, state))
    dispatcher.broadcast_message(OP_ROOM_STATE, payload, targets, nil, true)
end

local function commit_state(dispatcher, match_id, state)
    state.revision = state.revision + 1
    dispatcher.match_label_update(build_label(state))
    sync_public_entry(match_id, state)
    broadcast_room_state(dispatcher, match_id, state)
end

local function fetch_display_name(presence)
    local ok, users = pcall(nk.users_get_id, { presence.user_id })
    if ok and users and #users > 0 then
        local dn = users[1].display_name
        if type(dn) == "string" and dn:match("%S") ~= nil then
            return dn
        end
        local un = users[1].username
        if type(un) == "string" and un:match("%S") ~= nil then
            return un
        end
    end
    if type(presence.username) == "string" and presence.username:match("%S") ~= nil then
        return presence.username
    end
    return "Goblin"
end

local function read_equipped_cosmetics(user_id)
    local empty = { skinId = "", hatId = "", gravestoneId = "" }
    local ok, objects = pcall(nk.storage_read, {
        { collection = "economy", key = "profile", user_id = user_id }
    })
    if not ok or not objects or #objects == 0 then
        return empty
    end

    local value = objects[1].value
    if type(value) ~= "table" then
        return empty
    end

    local owned = {}
    if type(value.ownedCosmetics) == "table" then
        for _, item_id in ipairs(value.ownedCosmetics) do
            if type(item_id) == "string" and item_id ~= "" then
                owned[item_id] = true
            end
        end
    end

    local function verified(item_id)
        if type(item_id) == "string" and item_id ~= "" and owned[item_id] then
            return item_id
        end
        return ""
    end

    return {
        skinId = verified(value.equippedSkinId),
        hatId = verified(value.equippedHatId),
        gravestoneId = verified(value.equippedGravestoneId)
    }
end

local function owns_hero(user_id, hero_id)
    if type(hero_id) ~= "string" or not ALL_HEROES[hero_id] then
        return false
    end
    if DEFAULT_OWNED_HEROES[hero_id] then
        return true
    end

    local ok, objects = pcall(nk.storage_read, {
        { collection = "economy", key = "profile", user_id = user_id }
    })
    if not ok or not objects or #objects == 0 then
        return false
    end

    local value = objects[1].value
    if type(value) ~= "table" or type(value.ownedHeroes) ~= "table" then
        return false
    end

    for _, owned in ipairs(value.ownedHeroes) do
        if owned == hero_id then
            return true
        end
    end
    return false
end

local function resolve_server_endpoint(context)
    local env = context.env or {}
    local address = env["MATCH_SERVER_ADDRESS"] or "127.0.0.1"
    local port = tonumber(env["MATCH_SERVER_PORT"] or "7777") or 7777
    local protocol = env["MATCH_SERVER_PROTOCOL"] or "SG-NET-001"
    local signing_key = env["ADMISSION_SIGNING_KEY"] or ""

    local ok, objects = pcall(nk.storage_read, {
        { collection = "server_registry", key = "default" }
    })
    if ok and objects and #objects > 0 and type(objects[1].value) == "table" then
        local reg = objects[1].value
        if type(reg.address) == "string" and reg.address:match("%S") ~= nil then
            address = reg.address
        end
        local reg_port = tonumber(reg.port)
        if reg_port and reg_port >= 1 and reg_port <= 65535 then
            port = reg_port
        end
        if type(reg.protocol) == "string" and reg.protocol:match("%S") ~= nil then
            protocol = reg.protocol
        end
    end

    return address, port, protocol, signing_key
end

local function mint_ticket(match_id, member, format, expires_at_unix, signing_key, arena_id, bots)
    local payload = {
        matchId = match_id,
        userId = member.userId,
        characterId = member.characterId,
        team = member.team,
        format = format,
        expiresAtUnix = expires_at_unix,
        nonce = nk.uuid_v4(),
        arenaId = arena_id
    }
    if type(member.skinId) == "string" and member.skinId ~= "" then
        payload.skinId = member.skinId
    end
    if type(member.hatId) == "string" and member.hatId ~= "" then
        payload.hatId = member.hatId
    end
    if type(member.gravestoneId) == "string" and member.gravestoneId ~= "" then
        payload.gravestoneId = member.gravestoneId
    end
    if bots ~= "" then
        payload.bots = bots
    end
    local payload_json = nk.json_encode(payload)
    local encoded_payload = base64url(payload_json)
    if type(signing_key) == "string" and #signing_key > 0 then
        local sig_hex = to_hex(nk.hmac_sha256_hash(encoded_payload, signing_key))
        return encoded_payload .. "." .. sig_hex
    end
    return encoded_payload
end

local function signal_response(state, err, match_id, extra)
    local res = {
        error = err,
        state = build_room_dto(match_id, state)
    }
    if extra then
        for k, v in pairs(extra) do
            res[k] = v
        end
    end
    return state, nk.json_encode(res)
end

function M.match_init(context, params)
    local p = params or {}
    local fmt = normalize_format(p.format) or "OneVsOne"
    local arena_id = VALID_ARENAS[p.arenaId] and p.arenaId or DEFAULT_ARENA
    local is_public = p.isPublic == true
    local code = is_valid_code(p.code) and p.code or "000000"

    local state = {
        code = code,
        format = fmt,
        arenaId = arena_id,
        isPublic = is_public,
        status = "Open",
        leaderUserId = "",
        members = {},
        presences = {},
        revision = 1,
        emptyTicks = 0,
        startingTicks = 0,
        allocationsByUser = nil
    }

    save_code_entry(code, context.match_id)
    return state, TICK_RATE, build_label(state)
end

function M.match_join_attempt(context, dispatcher, tick, state, presence, metadata)
    if state.status ~= "Open" then
        return state, false, "unavailable"
    end
    if find_member(state, presence.user_id) ~= nil then
        return state, true
    end
    if #state.members >= capacity_of(state.format) then
        return state, false, "full"
    end
    return state, true
end

function M.match_join(context, dispatcher, tick, state, presences)
    for _, presence in ipairs(presences) do
        state.presences[presence.session_id] = presence
        if find_member(state, presence.user_id) == nil then
            -- The host can give the last slot to an AI between the join attempt and the join: the player keeps it.
            if #state.members >= capacity_of(state.format) then
                remove_last_bot(state)
            end
            local per_team = capacity_of(state.format) / 2
            local team = count_team(state, "TeamA") < per_team and "TeamA" or "TeamB"
            local cosmetics = read_equipped_cosmetics(presence.user_id)
            state.members[#state.members + 1] = {
                userId = presence.user_id,
                displayName = fetch_display_name(presence),
                characterId = "tinkerer",
                team = team,
                isReady = false,
                skinId = cosmetics.skinId,
                hatId = cosmetics.hatId,
                gravestoneId = cosmetics.gravestoneId
            }
            if state.leaderUserId == "" then
                state.leaderUserId = presence.user_id
            end
        end
    end

    state.emptyTicks = 0
    commit_state(dispatcher, context.match_id, state)
    return state
end

function M.match_leave(context, dispatcher, tick, state, presences)
    local left_users = {}
    for _, presence in ipairs(presences) do
        state.presences[presence.session_id] = nil
        left_users[presence.user_id] = true
    end

    local removed_any = false
    for user_id, _ in pairs(left_users) do
        if not has_presence_for_user(state, user_id) then
            local _, idx = find_member(state, user_id)
            if idx then
                table.remove(state.members, idx)
                removed_any = true
            end
        end
    end

    if count_humans(state) == 0 then
        delete_code_entry(state.code)
        delete_public_entry(context.match_id)
        return nil
    end

    if removed_any then
        if find_member(state, state.leaderUserId) == nil then
            state.leaderUserId = first_human(state).userId
        end
        commit_state(dispatcher, context.match_id, state)
    end

    return state
end

function M.match_loop(context, dispatcher, tick, state, messages)
    if #state.members == 0 then
        state.emptyTicks = state.emptyTicks + 1
        if state.emptyTicks >= EMPTY_CLOSE_TICKS then
            delete_code_entry(state.code)
            delete_public_entry(context.match_id)
            return nil
        end
    else
        state.emptyTicks = 0
    end

    if state.status == "Starting" then
        state.startingTicks = state.startingTicks + 1
        if state.startingTicks >= STARTING_CLOSE_TICKS then
            delete_code_entry(state.code)
            delete_public_entry(context.match_id)
            return nil
        end
    end

    return state
end

function M.match_terminate(context, dispatcher, tick, state, grace_seconds)
    if state and state.code then
        delete_code_entry(state.code)
    end
    delete_public_entry(context.match_id)
    return state
end

function M.match_signal(context, dispatcher, tick, state, data)
    local ok, req = pcall(nk.json_decode, data or "")
    if not ok or type(req) ~= "table" then
        return signal_response(state, "Unavailable", context.match_id)
    end

    local action = req.action
    local user_id = req.userId
    if type(action) ~= "string" or type(user_id) ~= "string" or user_id == "" then
        return signal_response(state, "NotSignedIn", context.match_id)
    end

    if action == "get_summary" then
        return state, nk.json_encode({
            error = "None",
            lobbyId = context.match_id,
            status = state.status,
            memberCount = #state.members,
            capacity = capacity_of(state.format)
        })
    end

    if action == "get_state" then
        if find_member(state, user_id) == nil then
            return state, nk.json_encode({ error = "NotFound" })
        end
        local extra = nil
        if state.allocationsByUser and state.allocationsByUser[user_id] then
            extra = { allocation = state.allocationsByUser[user_id] }
        end
        return signal_response(state, "None", context.match_id, extra)
    end

    if action == "set_ready" then
        local member = find_member(state, user_id)
        if not member then
            return signal_response(state, "NotFound", context.match_id)
        end
        if state.status ~= "Open" then
            return signal_response(state, "Unavailable", context.match_id)
        end
        local ready = req.ready == true
        if ready and not owns_hero(user_id, member.characterId) then
            return signal_response(state, "HeroLocked", context.match_id)
        end
        member.isReady = ready
        commit_state(dispatcher, context.match_id, state)
        return signal_response(state, "None", context.match_id)
    end

    if action == "select_hero" then
        local member = find_member(state, user_id)
        if not member then
            return signal_response(state, "NotFound", context.match_id)
        end
        if state.status ~= "Open" then
            return signal_response(state, "Unavailable", context.match_id)
        end
        if member.isReady then
            return signal_response(state, "NotReady", context.match_id)
        end
        local hero_id = req.characterId
        if not owns_hero(user_id, hero_id) then
            return signal_response(state, "HeroLocked", context.match_id)
        end
        member.characterId = hero_id
        commit_state(dispatcher, context.match_id, state)
        return signal_response(state, "None", context.match_id)
    end

    if action == "configure" then
        if user_id ~= state.leaderUserId then
            return signal_response(state, "NotHost", context.match_id)
        end
        if state.status ~= "Open" then
            return signal_response(state, "Unavailable", context.match_id)
        end
        local next_format = req.format ~= nil and normalize_format(req.format) or state.format
        if not next_format then
            return signal_response(state, "Unavailable", context.match_id)
        end
        local next_arena = req.arenaId ~= nil and req.arenaId or state.arenaId
        if not VALID_ARENAS[next_arena] then
            return signal_response(state, "Unavailable", context.match_id)
        end
        local next_public = req.isPublic ~= nil and (req.isPublic == true) or state.isPublic
        local new_cap = capacity_of(next_format)
        if count_humans(state) > new_cap then
            return signal_response(state, "Full", context.match_id)
        end
        while #state.members > new_cap do
            remove_last_bot(state)
        end
        local format_changed = next_format ~= state.format
        state.format = next_format
        state.arenaId = next_arena
        state.isPublic = next_public
        -- Other settings must not move an AI out of the team the host put it in.
        if format_changed then
            rebalance_teams(state)
        end
        commit_state(dispatcher, context.match_id, state)
        return signal_response(state, "None", context.match_id)
    end

    -- Host only. No botId adds an AI to a team, an empty difficulty removes the AI.
    if action == "set_bot" then
        if user_id ~= state.leaderUserId then
            return signal_response(state, "NotHost", context.match_id)
        end
        if state.status ~= "Open" then
            return signal_response(state, "Unavailable", context.match_id)
        end
        local difficulty = req.difficulty
        local removes = difficulty == ""
        if not removes and not BOT_DIFFICULTIES[difficulty or 0] then
            return signal_response(state, "Unavailable", context.match_id)
        end
        if type(req.botId) == "string" and req.botId ~= "" then
            local bot, idx = find_member(state, req.botId)
            if not bot or not bot.botDifficulty then
                return signal_response(state, "NotFound", context.match_id)
            end
            if removes then
                table.remove(state.members, idx)
            else
                bot.botDifficulty = difficulty
            end
        else
            if removes or (req.team ~= "TeamA" and req.team ~= "TeamB") then
                return signal_response(state, "Unavailable", context.match_id)
            end
            if count_team(state, req.team) >= capacity_of(state.format) / 2 then
                return signal_response(state, "Full", context.match_id)
            end
            add_bot(state, req.team, difficulty)
        end
        commit_state(dispatcher, context.match_id, state)
        return signal_response(state, "None", context.match_id)
    end

    if action == "start_match" then
        if user_id ~= state.leaderUserId then
            return signal_response(state, "NotHost", context.match_id)
        end
        if state.status == "Starting" then
            local existing_alloc = state.allocationsByUser and state.allocationsByUser[user_id] or nil
            return signal_response(state, "None", context.match_id, { allocation = existing_alloc })
        end
        local cap = capacity_of(state.format)
        if #state.members < cap then
            return signal_response(state, "NotReady", context.match_id)
        end
        for _, member in ipairs(state.members) do
            if not member.isReady then
                return signal_response(state, "NotReady", context.match_id)
            end
            if not member.botDifficulty and not owns_hero(member.userId, member.characterId) then
                return signal_response(state, "HeroLocked", context.match_id)
            end
        end

        state.status = "Starting"
        state.startingTicks = 0
        delete_code_entry(state.code)
        commit_state(dispatcher, context.match_id, state)

        local address, port, protocol, signing_key = resolve_server_endpoint(context)
        local match_id = "m-" .. nk.uuid_v4()
        local expires_at_unix = os.time() + TICKET_TTL_SECONDS
        local allocs = {}
        local bots = encode_bots(state)

        for _, member in ipairs(state.members) do
            if not member.botDifficulty then
                -- Re-read authoritative equipped cosmetics from Nakama storage; never trust client input.
                local cosmetics = read_equipped_cosmetics(member.userId)
                member.skinId = cosmetics.skinId
                member.hatId = cosmetics.hatId
                member.gravestoneId = cosmetics.gravestoneId
                local ticket = mint_ticket(match_id, member, state.format, expires_at_unix, signing_key, state.arenaId, bots)
                local alloc_dto = {
                    matchId = match_id,
                    address = address,
                    port = port,
                    arenaId = state.arenaId,
                    protocolVersion = protocol,
                    admissionCredential = ticket,
                    expiresAtUnix = expires_at_unix
                }
                allocs[member.userId] = alloc_dto

                -- Target only this member's presences so no other player receives their credential.
                local targets = presences_for_user(state, member.userId)
                if #targets > 0 then
                    dispatcher.broadcast_message(OP_MATCH_ALLOCATED, nk.json_encode(alloc_dto), targets, nil, true)
                end
            end
        end

        state.allocationsByUser = allocs
        return signal_response(state, "None", context.match_id, { allocation = allocs[user_id] })
    end

    return signal_response(state, "Unavailable", context.match_id)
end

return M
