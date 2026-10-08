public interface IImageDeletionQueue
{
    ValueTask EnqueueAsync(ImageDeletionJob job);
    ValueTask<ImageDeletionJob> DequeueAsync(CancellationToken cancellationToken);
}