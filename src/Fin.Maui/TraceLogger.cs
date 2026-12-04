using Microsoft.Extensions.Logging;
namespace Fin.Maui;
sealed class TraceLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string category) => new L(category);
    public void Dispose() { }
    sealed class L(string cat) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Warning;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> f)
            => Fin.Core.Trace.Write($"LOG {level} {cat}: {f(state, ex)} {ex}");
    }
}
