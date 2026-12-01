using System.Threading.Channels;
using CanteenX.API.Model;

namespace CanteenX.API.Services.Audit
{
    public sealed class AuditLogQueue
    {
        private readonly Channel<AdminAuditLog> _channel;

        public AuditLogQueue()
        {
            var options = new BoundedChannelOptions(5000)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            };

            _channel = Channel.CreateBounded<AdminAuditLog>(options);
        }

        public void Enqueue(AdminAuditLog log)
        {
            _channel.Writer.TryWrite(log);
        }

        public ChannelReader<AdminAuditLog> Reader => _channel.Reader;
    }
}