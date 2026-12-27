using PipingIso.App;

// PipingIso [--port 5127] [--no-browser]
int port = 5127; bool open = true;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--port") port = int.Parse(args[++i]);
    else if (args[i] == "--no-browser") open = false;
}
new Server().Run(port, open);
