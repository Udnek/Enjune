using System.Diagnostics;
using System.Runtime.CompilerServices;
using Enjune.Misc;
using Enjune.Parallelism;

namespace Enjune.Logger;

public static partial class Logger
{
    private static readonly LoggerPrinter PrintWorker = new();
    private static uint _messageCounter = 0;
    private static bool _useCurrentThread = false;

    /// <summary>
    /// Gracefully stops parallel logger, but you are still able to use it
    /// </summary>
    public static void StopParallelWorker()
    {
        _useCurrentThread = true;
        if (PrintWorker.HasStarted)
            PrintWorker.Stop();
    }
    
    public static bool IgnoreDebugLogs { get; set; } = true;
    
    public static void Info(object author, object? msg, [CallerMemberName] string member = "") 
        => Print(author, member, msg, "INF", false);

    public static void Warn(object author, object? msg, [CallerMemberName] string member = "") 
        => Print(author, member, msg, "WRN", false, ConsoleColor.Yellow);
    
    public static void Error(object author, object? msg, [CallerMemberName] string member = "") 
        => Print(author, member, $"{msg}; stacktrace: \n{Environment.StackTrace}", "ERR", false, ConsoleColor.Red);
    
    [Conditional("DEBUG")]
    public static void Debug(object author, object? msg, [CallerMemberName] string member = "") 
        => Print(author, member, msg, "DBG", true, ConsoleColor.Green);

    private static void Print(object author, string member, object? msg, string severityType, bool isDebug, ConsoleColor? msgColor = null)
    {
        var domain = GetRegisteredDomainFor(author as Type ?? author.GetType()) ?? Domain.Default;
        if (IgnoreDebugLogs && isDebug && !EnabledDebugDomains.Contains(domain))
            return;
        
        var logParams = GetLogParams(author);
        var msgId = Interlocked.Add(ref _messageCounter, 1);
        var job = new PrinterJob
        {
            Domain = domain,
            AuthorName = GetAuthorName(author, logParams?.Mtd ?? LogParamsAttribute.Method.FancyTypeToString),
            Member = member,
            LogCallingMember = logParams?.LogCallingMethod ?? false,
            Message = msg,
            SeverityType = severityType,
            MessageColor = msgColor
        };

        if (_useCurrentThread)
        {
            PrintWorker.PrintInCurrentThread(job);
            return;
        }
        
        if (!PrintWorker.HasStarted) 
            PrintWorker.Start(1); //"LoggerPrinter"
        
        PrintWorker.Enqueue(msgId, job);
    }
}