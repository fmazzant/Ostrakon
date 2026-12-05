using Mafesoft.Logging.Ostrakon.Tutorial;

#if DEBUG
// Started from the IDE in Debug, with no arguments, run every lesson. Kept here, not in TutorialRunner, so the tests
// can still drive the runner with their own arguments; from the command line, the arguments given are kept.
if (args.Length == 0)
{
    args = ["all"];
}
#endif

Console.OutputEncoding = System.Text.Encoding.UTF8;

return await TutorialRunner.RunAsync(args, Console.Out);
