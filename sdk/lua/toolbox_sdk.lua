-- Toolbox Lua SDK — 单文件、零外部依赖（内置精简 JSON 编解码）
local M = { _actions = {}, data_dir = os.getenv("TOOLBOX_DATA_DIR") or "", temp_dir = os.getenv("TEMP") or "" }

-- ==================== 精简 JSON 编解码 ====================
local json = {}
local escape_map = { ['"'] = '\\"', ['\\'] = '\\\\', ['\b'] = '\\b', ['\f'] = '\\f', ['\n'] = '\\n', ['\r'] = '\\r', ['\t'] = '\\t' }

local function encode_str(s)
  return '"' .. s:gsub('[%z\1-\31\\"]', function(c)
    return escape_map[c] or string.format("\\u%04x", c:byte())
  end) .. '"'
end

local function is_array(t)
  local i = 0
  for _ in pairs(t) do
    i = i + 1
    if t[i] == nil then return false end
  end
  return i > 0
end

function json.encode(v)
  local tv = type(v)
  if v == nil then return "null"
  elseif tv == "boolean" then return tostring(v)
  elseif tv == "number" then return (v ~= v or v == math.huge or v == -math.huge) and "null" or tostring(v)
  elseif tv == "string" then return encode_str(v)
  elseif tv == "table" then
    local parts = {}
    if is_array(v) then
      for i = 1, #v do parts[i] = json.encode(v[i]) end
      return "[" .. table.concat(parts, ",") .. "]"
    else
      for k, val in pairs(v) do
        if type(k) == "string" and val ~= nil then
          parts[#parts + 1] = encode_str(k) .. ":" .. json.encode(val)
        end
      end
      return "{" .. table.concat(parts, ",") .. "}"
    end
  end
  return "null"
end

function json.decode(str)
  local pos = 1
  local function skip() pos = str:match("^%s*()", pos) end
  local parse_val
  local function parse_str()
    pos = pos + 1
    local out = {}
    while pos <= #str do
      local c = str:sub(pos, pos)
      if c == '"' then pos = pos + 1; return table.concat(out)
      elseif c == '\\' then
        pos = pos + 1
        local e = str:sub(pos, pos)
        local map = { ['"'] = '"', ['\\'] = '\\', ['/'] = '/', b = '\b', f = '\f', n = '\n', r = '\r', t = '\t' }
        if map[e] then out[#out + 1] = map[e]; pos = pos + 1
        elseif e == 'u' then
          local hex = tonumber(str:sub(pos + 1, pos + 4), 16) or 32
          out[#out + 1] = utf8.char(hex)
          pos = pos + 5
        else out[#out + 1] = e; pos = pos + 1 end
      else out[#out + 1] = c; pos = pos + 1 end
    end
    error("unterminated string")
  end
  parse_val = function()
    skip()
    local c = str:sub(pos, pos)
    if c == '"' then return parse_str()
    elseif c == '{' then
      pos = pos + 1; skip()
      local obj = {}
      if str:sub(pos, pos) == '}' then pos = pos + 1; return obj end
      while true do
        skip(); local k = parse_str()
        skip(); pos = pos + 1 -- ':'
        obj[k] = parse_val()
        skip()
        local ch = str:sub(pos, pos)
        pos = pos + 1
        if ch == '}' then return obj end
      end
    elseif c == '[' then
      pos = pos + 1; skip()
      local arr = {}
      if str:sub(pos, pos) == ']' then pos = pos + 1; return arr end
      while true do
        arr[#arr + 1] = parse_val()
        skip()
        local ch = str:sub(pos, pos)
        pos = pos + 1
        if ch == ']' then return arr end
      end
    elseif str:sub(pos, pos + 3) == "true" then pos = pos + 4; return true
    elseif str:sub(pos, pos + 4) == "false" then pos = pos + 5; return false
    elseif str:sub(pos, pos + 3) == "null" then pos = pos + 4; return nil
    else
      local num = str:match("^%-?%d+%.?%d*[eE]?[%+%-]?%d*", pos)
      pos = pos + #num
      return tonumber(num)
    end
  end
  return parse_val()
end

M.json = json

-- ==================== 协议层 ====================
local function send(obj)
  io.stdout:write(json.encode(obj) .. "\n")
  io.stdout:flush()
end

function M.action(id, fn)
  M._actions[id] = fn
end

function M.text_result(v) return { type = "text", value = tostring(v) } end
function M.files_result(list) return { type = "files", value = list } end
function M.json_result(v) return { type = "json", value = v } end

function M.run()
  for line in io.stdin:lines() do
    if line:match("%S") then
      local ok, msg = pcall(json.decode, line)
      if ok and type(msg) == "table" and msg.method then
        local m = msg.method
        if m == "initialize" then
          local p = msg.params or {}
          M.data_dir = p.dataDir or M.data_dir
          M.temp_dir = p.tempDir or M.temp_dir
          send({ id = msg.id, result = { ok = true, protocol = 1 } })
        elseif m == "invoke" then
          local p = msg.params or {}
          local fn = M._actions[p.action or ""]
          if not fn then
            send({ id = msg.id, error = { code = "E_UNKNOWN_ACTION", message = "未知动作：" .. tostring(p.action) } })
          else
            local ctx = {
              data_dir = M.data_dir,
              temp_dir = M.temp_dir,
              progress = function(pct, text)
                send({ method = "progress", params = { id = msg.id, percent = pct, message = text } })
              end,
              log = function(text, level)
                send({ method = "log", params = { id = msg.id, level = level or "info", text = tostring(text) } })
              end,
            }
            local run_ok, res = pcall(fn, p.args or {}, ctx)
            if run_ok then send({ id = msg.id, result = res or true })
            else send({ id = msg.id, error = { code = "E_INTERNAL", message = tostring(res) } }) end
          end
        elseif m == "shutdown" then
          return
        elseif msg.id ~= nil then
          send({ id = msg.id, error = { code = "E_UNKNOWN_METHOD", message = "未知方法：" .. tostring(m) } })
        end
      end
    end
  end
end

return M
