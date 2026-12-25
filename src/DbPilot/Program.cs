using DbPilot;

var parseResult = Cli.Build().Parse(args);
return Cli.ExitCode(parseResult, await parseResult.InvokeAsync());
