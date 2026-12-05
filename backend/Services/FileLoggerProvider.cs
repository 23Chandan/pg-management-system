using System.Collections.Concurrent;

namespace PgManagement.Api.Services;

public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;
    private readonly object _writeLock = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new(StringComparer.OrdinalIgnoreCase);

    public FileLoggerProvider(string logDirectory)
    {
        _logDirectory = logDirectory;
        Directory.CreateDirectory(_logDirectory);
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(name, this));

    internal void WriteEntry(string categoryName, LogLevel logLevel, EventId eventId, string message, Exception? exception)
    {
        var now = DateTime.Now;
        var timestamp = now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz");
        var line = $"[{timestamp}] [{logLevel}] [{categoryName}] {message}";
        if (exception is not null)
        {
            line += Environment.NewLine + exception;
        }

        var dailyLogPath = Path.Combine(_logDirectory, $"backend-{now:yyyy-MM-dd}.log");
        var isWhatsAppCategory = categoryName.Contains("WhatsApp", StringComparison.OrdinalIgnoreCase) ||
                                 categoryName.Contains("OnboardingPayment", StringComparison.OrdinalIgnoreCase) ||
                                 categoryName.Contains("Communications", StringComparison.OrdinalIgnoreCase);

        lock (_writeLock)
        {
            Directory.CreateDirectory(_logDirectory);
            File.AppendAllText(dailyLogPath, line + Environment.NewLine);

            if (isWhatsAppCategory)
            {
                var whatsappLogPath = Path.Combine(_logDirectory, "whatsapp.log");
                File.AppendAllText(whatsappLogPath, line + Environment.NewLine);
            }
        }
    }

    public void Dispose() => _loggers.Clear();

    private sealed class FileLogger : ILogger
    {
        private readonly string _categoryName;
        private readonly FileLoggerProvider _provider;

        public FileLogger(string categoryName, FileLoggerProvider provider)
        {
            _categoryName = categoryName;
            _provider = provider;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel)
        {
            if (logLevel == LogLevel.None) return false;
            if (logLevel >= LogLevel.Warning) return true;
            return _categoryName.StartsWith("PgManagement.Api", StringComparison.OrdinalIgnoreCase) &&
                   logLevel >= LogLevel.Information;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var message = formatter(state, exception);
            if (string.IsNullOrWhiteSpace(message) && exception is null) return;

            _provider.WriteEntry(_categoryName, logLevel, eventId, message, exception);
        }
    }
}
