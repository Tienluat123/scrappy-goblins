-- Scrappy Goblins — Authoritative Economy, Shop & Post-Match Coins (BE-005 / MOD-22)
-- Compatible with Nakama Server 3.37.0 Lua runtime.
-- Shares { collection = "economy", key = "profile", user_id = <uid> } with lobby_room.lua (BE-003).

local nk = require("nakama")

local COLLECTION_ECONOMY = "economy"
local KEY_PROFILE = "profile"
local COLLECTION_MATCH_RESULTS = "match_results"

-- Provisional DES-004 §4.6.12 values matching EconomyConfig.Default.
local STARTING_COINS = 300
local WIN_REWARD = 100
local DRAW_REWARD = 60
local LOSS_REWARD = 40
local TUTORIAL_REWARD = 100

local DEFAULT_OWNED_HEROES = { "tinkerer", "bruiser" }

local CATALOG = {
    ["sneak"] = { kind = "Hero", slot = nil, price = 300 },
    ["digger"] = { kind = "Hero", slot = nil, price = 300 },
    ["skin-rust"] = { kind = "Cosmetic", slot = "Skin", price = 150 },
    ["skin-moss"] = { kind = "Cosmetic", slot = "Skin", price = 150 },
    ["skin-gold"] = { kind = "Cosmetic", slot = "Skin", price = 150 },
    ["hat-goggles"] = { kind = "Cosmetic", slot = "Hat", price = 100 },
    ["hat-helmet"] = { kind = "Cosmetic", slot = "Hat", price = 100 },
    ["hat-crown"] = { kind = "Cosmetic", slot = "Hat", price = 100 },
    ["grave-wood"] = { kind = "Cosmetic", slot = "Gravestone", price = 50 },
    ["grave-stone"] = { kind = "Cosmetic", slot = "Gravestone", price = 50 },
    ["grave-gold"] = { kind = "Cosmetic", slot = "Gravestone", price = 50 }
}

local MAX_OPTIMISTIC_RETRIES = 3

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

local function contains(list, target)
    if type(list) ~= "table" then
        return false
    end
    for _, v in ipairs(list) do
        if v == target then
            return true
        end
    end
    return false
end

local function append_unique(list, item)
    if type(list) ~= "table" then
        list = {}
    end
    if not contains(list, item) then
        list[#list + 1] = item
    end
    return list
end

local function normalize_profile(raw)
    local p = type(raw) == "table" and raw or {}
    local coins = math.floor(tonumber(p.coins) or STARTING_COINS)
    if coins < 0 then
        coins = 0
    end

    local owned_heroes = {}
    for _, hero in ipairs(DEFAULT_OWNED_HEROES) do
        owned_heroes = append_unique(owned_heroes, hero)
    end
    if type(p.ownedHeroes) == "table" then
        for _, hero in ipairs(p.ownedHeroes) do
            if type(hero) == "string" and hero ~= "" then
                owned_heroes = append_unique(owned_heroes, hero)
            end
        end
    end

    local owned_cosmetics = {}
    if type(p.ownedCosmetics) == "table" then
        for _, item in ipairs(p.ownedCosmetics) do
            if type(item) == "string" and item ~= "" then
                owned_cosmetics = append_unique(owned_cosmetics, item)
            end
        end
    end

    return {
        coins = coins,
        ownedHeroes = owned_heroes,
        ownedCosmetics = owned_cosmetics,
        equippedSkinId = type(p.equippedSkinId) == "string" and p.equippedSkinId or "",
        equippedHatId = type(p.equippedHatId) == "string" and p.equippedHatId or "",
        equippedGravestoneId = type(p.equippedGravestoneId) == "string" and p.equippedGravestoneId or "",
        tutorialRewardClaimed = p.tutorialRewardClaimed == true
    }
end

local function read_profile(user_id)
    local ok, objects = pcall(nk.storage_read, {
        { collection = COLLECTION_ECONOMY, key = KEY_PROFILE, user_id = user_id }
    })
    if ok and objects and #objects > 0 then
        return normalize_profile(objects[1].value), objects[1].version, true
    end
    return normalize_profile(nil), "*", false
end

local function write_profile(user_id, profile, version)
    local ok, acks = pcall(nk.storage_write, {
        {
            collection = COLLECTION_ECONOMY,
            key = KEY_PROFILE,
            user_id = user_id,
            value = profile,
            version = version,
            permission_read = 0,
            permission_write = 0
        }
    })
    return ok and acks ~= nil and #acks > 0
end

local function update_profile_with_retry(user_id, mutator)
    for _ = 1, MAX_OPTIMISTIC_RETRIES do
        local profile, version, exists = read_profile(user_id)
        local should_write, code, extra = mutator(profile, exists)
        if not should_write then
            return profile, code, extra
        end
        if write_profile(user_id, profile, version) then
            return profile, code, extra
        end
    end
    local latest = read_profile(user_id)
    return latest, "Failed", nil
end

local function slot_field(slot)
    if slot == "Skin" then return "equippedSkinId" end
    if slot == "Hat" then return "equippedHatId" end
    if slot == "Gravestone" then return "equippedGravestoneId" end
    return nil
end

local function to_hex(raw)
    return (raw:gsub(".", function(c)
        return string.format("%02x", string.byte(c))
    end))
end

local function is_valid_match_id(match_id)
    return type(match_id) == "string"
        and #match_id >= 1
        and #match_id <= 128
        and match_id:match("^[A-Za-z0-9._:%-]+$") ~= nil
end

local function canonical_result_hash(req)
    local parts = {}
    parts[#parts + 1] = tostring(req.matchId or "")
    parts[#parts + 1] = tostring(req.outcome or "")
    parts[#parts + 1] = tostring(req.winnerTeamId or "")
    parts[#parts + 1] = tostring(req.terminationReason or "")

    local sorted = {}
    if type(req.participants) == "table" then
        for _, p in ipairs(req.participants) do
            if type(p) == "table" then
                sorted[#sorted + 1] = table.concat({
                    tostring(p.userId or ""),
                    tostring(p.teamId or ""),
                    tostring(math.floor(tonumber(p.aliveTurns) or 0)),
                    tostring(math.floor(tonumber(p.humanTurns) or 0)),
                    p.abandoned == true and "1" or "0"
                }, ":")
            end
        end
    end
    table.sort(sorted)
    for _, s in ipairs(sorted) do
        parts[#parts + 1] = s
    end

    local canonical = table.concat(parts, "|")
    local digest = nk.sha256_hash(canonical)
    if #digest == 32 then
        return to_hex(digest)
    end
    return tostring(digest):lower()
end

local function calculate_grants(req)
    local grants = {}
    local termination = tostring(req.terminationReason or "")
    local outcome = tostring(req.outcome or "")
    local winner = tostring(req.winnerTeamId or "")

    if type(req.participants) ~= "table" then
        return grants
    end

    -- AI goblins are not participants. With players in one team only, the match was against the AI and pays
    -- nothing, like Offline Practice; otherwise a private room against an Easy AI would print Coins.
    local teams = {}
    for _, p in ipairs(req.participants) do
        if type(p) == "table" and type(p.userId) == "string" and p.userId ~= "" then
            teams[tostring(p.teamId or "")] = true
        end
    end
    local versus_players = teams["TeamA"] == true and teams["TeamB"] == true

    for _, p in ipairs(req.participants) do
        if type(p) == "table" and type(p.userId) == "string" and p.userId ~= "" then
            local amount = 0
            if versus_players and termination ~= "TechnicalFailure" and p.abandoned ~= true then
                local base = 0
                if outcome == "Draw" then
                    base = DRAW_REWARD
                elseif outcome == "Winner" and winner ~= "" then
                    base = (tostring(p.teamId or "") == winner) and WIN_REWARD or LOSS_REWARD
                end

                local alive = math.max(0, math.floor(tonumber(p.aliveTurns) or 0))
                local human = math.max(0, math.floor(tonumber(p.humanTurns) or 0))
                if alive <= 0 then
                    amount = base
                else
                    local clamped = math.min(human, alive)
                    amount = math.floor(base * clamped / alive)
                end
            end
            grants[p.userId] = amount
        end
    end

    return grants
end

local function rpc_economy_get_profile(context, payload)
    local user_id = require_user(context)
    if not user_id then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local profile, code = update_profile_with_retry(user_id, function(p, exists)
        if not exists then
            return true, "Ok", nil
        end
        return false, "Ok", nil
    end)

    return nk.json_encode({ error = code, profile = profile })
end

local function rpc_economy_buy_item(context, payload)
    local user_id = require_user(context)
    if not user_id then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local req = decode_payload(payload)
    local item_id = req and req.itemId
    local item = type(item_id) == "string" and CATALOG[item_id] or nil
    if not item then
        local current = read_profile(user_id)
        return nk.json_encode({ error = "UnknownItem", profile = current })
    end

    local profile, code = update_profile_with_retry(user_id, function(p)
        local target_list = item.kind == "Hero" and p.ownedHeroes or p.ownedCosmetics
        if contains(target_list, item_id) then
            return false, "AlreadyOwned", nil
        end
        if p.coins < item.price then
            return false, "NotEnoughCoins", nil
        end

        p.coins = p.coins - item.price
        if item.kind == "Hero" then
            p.ownedHeroes = append_unique(p.ownedHeroes, item_id)
        else
            p.ownedCosmetics = append_unique(p.ownedCosmetics, item_id)
        end
        return true, "Ok", nil
    end)

    return nk.json_encode({ error = code, profile = profile })
end

local function rpc_economy_equip_cosmetic(context, payload)
    local user_id = require_user(context)
    if not user_id then
        return nk.json_encode({ error = "NotSignedIn" })
    end

    local req = decode_payload(payload)
    local field = req and slot_field(req.slot) or nil
    if not field then
        local current = read_profile(user_id)
        return nk.json_encode({ error = "UnknownItem", profile = current })
    end

    local item_id = req.itemId
    if item_id ~= nil and type(item_id) ~= "string" then
        local current = read_profile(user_id)
        return nk.json_encode({ error = "UnknownItem", profile = current })
    end

    local is_clear = (item_id == nil or item_id == "")
    if not is_clear then
        local item = CATALOG[item_id]
        if not item or item.kind ~= "Cosmetic" or item.slot ~= req.slot then
            local current = read_profile(user_id)
            return nk.json_encode({ error = "UnknownItem", profile = current })
        end
    end

    local profile, code = update_profile_with_retry(user_id, function(p)
        if not is_clear and not contains(p.ownedCosmetics, item_id) then
            return false, "NotOwned", nil
        end
        local next_val = is_clear and "" or item_id
        if p[field] == next_val then
            return false, "Ok", nil
        end
        p[field] = next_val
        return true, "Ok", nil
    end)

    return nk.json_encode({ error = code, profile = profile })
end

local function rpc_economy_claim_tutorial_reward(context, payload)
    local user_id = require_user(context)
    if not user_id then
        return nk.json_encode({ error = "NotSignedIn", granted = 0 })
    end

    local profile, code, granted = update_profile_with_retry(user_id, function(p)
        if p.tutorialRewardClaimed then
            return false, "AlreadyClaimed", 0
        end
        p.tutorialRewardClaimed = true
        p.coins = p.coins + TUTORIAL_REWARD
        return true, "Ok", TUTORIAL_REWARD
    end)

    return nk.json_encode({ error = code, granted = granted or 0, profile = profile })
end

local function rpc_economy_submit_match_result(context, payload)
    -- Trusted Dedicated Server HTTP-key only; reject authenticated client calls.
    if context and context.user_id and context.user_id ~= "" then
        error("Forbidden: economy_submit_match_result is restricted to trusted server instances.")
    end

    local req = decode_payload(payload)
    if not req or not is_valid_match_id(req.matchId) then
        return nk.json_encode({ error = "InvalidMatchResult" })
    end

    local match_id = req.matchId
    local payload_hash = canonical_result_hash(req)

    local ok_read, existing_objs = pcall(nk.storage_read, {
        { collection = COLLECTION_MATCH_RESULTS, key = match_id }
    })
    if ok_read and existing_objs and #existing_objs > 0 and type(existing_objs[1].value) == "table" then
        local existing = existing_objs[1].value
        if existing.payloadHash == payload_hash then
            return nk.json_encode({
                error = "Ok",
                duplicate = true,
                matchId = match_id,
                grants = existing.grants or {}
            })
        end
        return nk.json_encode({ error = "Conflict", matchId = match_id })
    end

    local grants = calculate_grants(req)
    local record = {
        matchId = match_id,
        payloadHash = payload_hash,
        outcome = tostring(req.outcome or ""),
        winnerTeamId = tostring(req.winnerTeamId or ""),
        terminationReason = tostring(req.terminationReason or ""),
        grants = grants,
        recordedAtUnix = os.time()
    }

    local receipt_write = {
        collection = COLLECTION_MATCH_RESULTS,
        key = match_id,
        value = record,
        version = "*",
        permission_read = 0,
        permission_write = 0
    }

    -- Write the receipt and every Coin grant in a single atomic storage_write call so a
    -- profile failure never strands a match as "duplicate" without granting Coins.
    for _ = 1, MAX_OPTIMISTIC_RETRIES do
        local writes = { receipt_write }
        for uid, amount in pairs(grants) do
            if amount > 0 then
                local profile, version = read_profile(uid)
                profile.coins = profile.coins + amount
                writes[#writes + 1] = {
                    collection = COLLECTION_ECONOMY,
                    key = KEY_PROFILE,
                    user_id = uid,
                    value = profile,
                    version = version,
                    permission_read = 0,
                    permission_write = 0
                }
            end
        end

        local ok_write = pcall(nk.storage_write, writes)
        if ok_write then
            return nk.json_encode({
                error = "Ok",
                duplicate = false,
                matchId = match_id,
                grants = grants
            })
        end

        -- Check if a concurrent duplicate submission won the create-only receipt write.
        local ok_re, re_objs = pcall(nk.storage_read, {
            { collection = COLLECTION_MATCH_RESULTS, key = match_id }
        })
        if ok_re and re_objs and #re_objs > 0 and type(re_objs[1].value) == "table" then
            local existing = re_objs[1].value
            if existing.payloadHash == payload_hash then
                return nk.json_encode({
                    error = "Ok",
                    duplicate = true,
                    matchId = match_id,
                    grants = existing.grants or {}
                })
            end
            return nk.json_encode({ error = "Conflict", matchId = match_id })
        end
    end

    return nk.json_encode({ error = "Unavailable", matchId = match_id })
end

nk.register_rpc(rpc_economy_get_profile, "economy_get_profile")
nk.register_rpc(rpc_economy_buy_item, "economy_buy_item")
nk.register_rpc(rpc_economy_equip_cosmetic, "economy_equip_cosmetic")
nk.register_rpc(rpc_economy_claim_tutorial_reward, "economy_claim_tutorial_reward")
nk.register_rpc(rpc_economy_submit_match_result, "economy_submit_match_result")
