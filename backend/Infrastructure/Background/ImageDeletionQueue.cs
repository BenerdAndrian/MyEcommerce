using System.Threading.Channels;

public class ImageDeletionQueue : IImageDeletionQueue
{
    private readonly Channel<ImageDeletionJob> _queue = Channel.CreateUnbounded<ImageDeletionJob>();
    public async ValueTask EnqueueAsync(ImageDeletionJob job)
    {
        await _queue.Writer.WriteAsync(job);
    }

    public async ValueTask<ImageDeletionJob> DequeueAsync(CancellationToken cancellationToken)
    {
         return await _queue.Reader.ReadAsync(cancellationToken);
    }

}