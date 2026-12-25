if (args.Length is < 2 or > 4 || args.Length >= 3 && args[2] is not ("guides" or "inspect" or "full" or "bindings" or "staff-guides" or "staff-sample" or "staff-pack" or "staff-bindings" or "mobility" or "cadence" or "response" or "action"))
{
    Console.Error.WriteLine("HeroSpritePack <game project> <work> [guides|inspect|full|bindings|staff-guides|staff-sample|staff-pack|staff-bindings|mobility|cadence|response|action] [ln,lu,...]");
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
        case "response": ResponsePack.Build(project, work); break;
        case "action": ActionPack.Build(work); break;
        case "cadence": HeroCadence.Build(project, work); break;
        case "mobility": MobilityPack.Build(work); break;
        case "staff-guides": StaffSpec.Guides(project, work); break;
        case "staff-sample": StaffPacking.Build(work, sample: true); break;
        case "staff-pack": StaffPacking.Build(work, sample: false); break;
        case "staff-bindings": StaffBindings.Prepare(project, work); break;
    }
    return 0;
}
catch (Exception exception) when (exception is InvalidDataException or IOException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(exception.Message);
    return 65;
}
