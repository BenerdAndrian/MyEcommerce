// Trả lời bình luận: tác giả bình luận gốc được báo (trừ khi tự trả lời chính mình)
public sealed class CommentRepliedNotificationRule(INotificationPublisher publisher) : IDomainEventHandler<CommentReplied>
{
    public async Task HandleAsync(CommentReplied e, CancellationToken cancellationToken)
    {
        if (e.RootAuthorId == e.ReplierUserId)
            return;

        await publisher.PublishAsync(new NotificationRequest(
            $"{e.EventId}:{nameof(CommentRepliedNotificationRule)}:author",
            NotificationTypes.CommentReplied,
            e.ReplierIsShop ? "Shop đã trả lời bình luận của bạn" : "Có người trả lời bình luận của bạn",
            $"Bình luận #{e.RootCommentId} của bạn có câu trả lời mới.",
            [e.RootAuthorId],
            new { entityType = "comment", entityId = e.RootCommentId, replyId = e.ReplyId, productId = e.ProductId,
                  link = $"/products/{e.ProductId}#comment-{e.RootCommentId}" }), cancellationToken);
    }
}
