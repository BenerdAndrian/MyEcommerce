// Có người trả lời bình luận gốc (phát trong cùng transaction với câu trả lời, sau khi có Id)
public sealed record CommentReplied(
    int ReplyId,
    int RootCommentId,
    int ProductId,
    int RootAuthorId,
    int ReplierUserId,
    bool ReplierIsShop) : DomainEvent;
