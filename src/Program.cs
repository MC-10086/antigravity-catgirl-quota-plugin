using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Web.Script.Serialization;

internal static class Program {
    [STAThread]
    static int Main(string[] args) {
        if(args.Length==1 && (args[0]=="--turn-start" || args[0]=="--turn-end")){
            try{using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
                TurnUsage.HandleHook(reader.ReadToEnd(),args[0]=="--turn-end");}
            catch(Exception e){Console.Error.WriteLine("QuotaBuddy: "+e.GetType().Name);}
            Console.WriteLine("{}");return 0;
        }
        if(args.Length!=1 || args[0]!="--mcp") return 2;
        AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
        var app=new Application();
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        var widget=new Widget();
        var input=new Thread(()=>Serve(app));
        input.IsBackground=true; input.Start();
        app.Run();
        widget.Dispose();
        return 0;
    }
    static void Serve(Application app) {
        var json=new JavaScriptSerializer();
        try {
            using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
            using(var writer=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)) {AutoFlush=true}) {
                string line;
                while((line=reader.ReadLine())!=null) {
                    object parsed;
                    try { parsed=json.DeserializeObject(line); }
                    catch(ArgumentException) { WriteError(writer,json,null,-32700,"Parse error");continue; }
                    catch(InvalidOperationException) { WriteError(writer,json,null,-32700,"Parse error");continue; }
                    var req=parsed as Dictionary<string,object>;
                    if(req==null || !req.ContainsKey("jsonrpc") || !object.Equals(req["jsonrpc"],"2.0")
                        || !req.ContainsKey("method") || !(req["method"] is string)) {
                        WriteError(writer,json,null,-32600,"Invalid Request");continue;
                    }
                    if(!req.ContainsKey("id")) continue;
                    object result;
                    switch(Convert.ToString(req["method"])) {
                        case "initialize":
                            var options=req.ContainsKey("params") ? req["params"] as Dictionary<string,object>:null;
                            var v=options!=null && options.ContainsKey("protocolVersion")?Convert.ToString(options["protocolVersion"]):"";
                            if(v!="2024-11-05" && v!="2025-03-26" && v!="2025-06-18" && v!="2025-11-25") v="2025-11-25";
                            result=new {protocolVersion=v,capabilities=new {tools=new {}},serverInfo=new {name="antigravity-catgirl-quota-plugin",version="0.3.37"}};
                            break;
                        case "ping": result=new {};break;
                        case "tools/list": result=new {tools=new object[0]}; break;
                        default: WriteError(writer,json,req["id"],-32601,"Method not found");continue;
                    }
                    writer.WriteLine(json.Serialize(new {jsonrpc="2.0", id=req["id"],result=result}));
                }
            }
        } catch(Exception e) {Console.Error.WriteLine(e.GetType().Name);}
        finally {app.Dispatcher.BeginInvoke(new Action(()=>app.Shutdown()));}
    }
    static void WriteError(StreamWriter writer,JavaScriptSerializer json,object id,int code,string message) {
        writer.WriteLine(json.Serialize(new {jsonrpc="2.0",id=id,error=new {code=code,message=message}}));
    }
}
