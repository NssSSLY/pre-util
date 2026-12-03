from toolbox_sdk import plugin, text_result, json_result, PluginError


@plugin.action("stats")
def stats(args, ctx):
    text = args.get("text", "")
    if not text:
        raise PluginError("请输入文本内容")
    ctx.log(f"收到 {len(text)} 个字符")
    ctx.progress(50, "正在统计…")
    lines = text.splitlines()
    words = text.split()
    result = {
        "characters": len(text),
        "characters_no_spaces": len(text.replace(" ", "").replace("\t", "").replace("\n", "").replace("\r", "")),
        "words": len(words),
        "lines": len(lines),
    }
    ctx.progress(100, "完成")
    return json_result(result)


@plugin.action("transform")
def transform(args, ctx):
    text = args.get("text", "")
    mode = args.get("mode", "大写")
    if mode == "大写":
        out = text.upper()
    elif mode == "小写":
        out = text.lower()
    elif mode == "去重排序行":
        out = "\n".join(sorted(set(text.splitlines())))
    else:
        out = text[::-1]
    return text_result(out)


if __name__ == "__main__":
    plugin.run()
