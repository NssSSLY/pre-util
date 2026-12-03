using System.Security.Cryptography;
using System.Text;
using Toolbox.Protocol;
using Toolbox.Sdk;

return await ToolboxPlugin.Create()
    .Action("hash", async (args, ctx) =>
    {
        var file = args.GetString("file") ?? throw new PluginError("请选择文件");
        if (!File.Exists(file)) throw new PluginError($"文件不存在：{file}");
        var algo = args.GetString("algorithm", "SHA256").ToUpperInvariant();

        ctx.Log($"开始计算 {Path.GetFileName(file)} 的 {algo}");
        ctx.Progress(10, "正在读取文件…");

        await using var fs = File.OpenRead(file);
        byte[] digest = algo switch
        {
            "MD5" => await MD5.HashDataAsync(fs, ctx.CancellationToken),
            "SHA1" => await SHA1.HashDataAsync(fs, ctx.CancellationToken),
            "SHA512" => await SHA512.HashDataAsync(fs, ctx.CancellationToken),
            _ => await SHA256.HashDataAsync(fs, ctx.CancellationToken),
        };

        ctx.Progress(100, "计算完成");
        var hex = Convert.ToHexStringLower(digest);
        var upper = args.GetBool("uppercase");
        return Results.Text($"{algo}: {(upper ? hex.ToUpperInvariant() : hex)}");
    })
    .Action("base64", (args, ctx) =>
    {
        var text = args.GetString("text") ?? "";
        var mode = args.GetString("mode", "编码");
        ctx.Progress(50, $"正在{mode}…");
        if (mode == "解码")
        {
            try { return Results.Text(Encoding.UTF8.GetString(Convert.FromBase64String(text.Trim()))); }
            catch (FormatException) { throw new PluginError("输入不是有效的 Base64 字符串"); }
        }
        return Results.Text(Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
    })
    .RunAsync();
