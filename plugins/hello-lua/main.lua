local sdk = require("toolbox_sdk")

sdk.action("repeat", function(args, ctx)
  local text = tostring(args.text or "")
  local times = math.max(1, math.min(50, math.floor(tonumber(args.times) or 3)))
  local sep = tostring(args.sep or "\n")
  ctx.progress(50, "正在生成…")
  local parts = {}
  for i = 1, times do
    parts[i] = text
  end
  ctx.log("已重复 " .. times .. " 次")
  return sdk.text_result(table.concat(parts, sep))
end)

sdk.run()
