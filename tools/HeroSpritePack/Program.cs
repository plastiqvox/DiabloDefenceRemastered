if (args.Length is < 2 or > 4 || args.Length >= 3 && args[2] is not ("guides" or "inspect" or "full" or "bindings"))
{
    Console.Error.WriteLine("HeroSpritePack <game project> <work> [guides|inspect|full|bindings] [ln,lu,...]");
    return 64;
}
try
{
    var project = Path.GetFullPath(args[0]);
    var work = Path.GetFullPath(args[1]);
    var mode = args.Length >= 3 ? args[2] : "full";
    var looks = args.Length == 4 ? args[3].Split(',') : new[] { "ln", "lu", "lt", "mn", "mu", "mt", "hn", "hu", "ht" };
    switch (mode)
    {
        case "guides": Guides.Generate(project, work, looks); break;
        case "inspect": Review.Inspect(work, looks); break;
        case "full": HeroPack.Build(project, work, looks); break;
        case "bindings": Bindings.Prepare(project, Path.Combine(work, "pack"), looks); break;
    }
    return 0;
}
catch (Exception exception) when (exception is InvalidDataException or IOException)
{
    Console.Error.WriteLine(exception.Message);
    return 65;
}
