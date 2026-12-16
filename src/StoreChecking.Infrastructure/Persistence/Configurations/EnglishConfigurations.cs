using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreChecking.Domain.Entities;

namespace StoreChecking.Infrastructure.Persistence.Configurations;

public sealed class EnglishWordConfiguration : IEntityTypeConfiguration<EnglishWord>
{
    public void Configure(EntityTypeBuilder<EnglishWord> e)
    {
        e.ToTable("english_words");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Word).HasColumnName("word");
        e.Property(x => x.Data).HasColumnName("data").HasColumnType("jsonb");
        e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        e.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}

public sealed class SavedSentenceConfiguration : IEntityTypeConfiguration<SavedSentence>
{
    public void Configure(EntityTypeBuilder<SavedSentence> e)
    {
        e.ToTable("speaking_saved");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Text).HasColumnName("text");
        e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("");
        e.Property(x => x.Context).HasColumnName("context").HasDefaultValue("");
        e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        e.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}

public sealed class EnglishCategoryConfiguration : IEntityTypeConfiguration<EnglishCategory>
{
    public void Configure(EntityTypeBuilder<EnglishCategory> e)
    {
        e.ToTable("english_categories");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Name).HasColumnName("name");
        e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        e.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}

public sealed class EnglishTopicConfiguration : IEntityTypeConfiguration<EnglishTopic>
{
    public void Configure(EntityTypeBuilder<EnglishTopic> e)
    {
        e.ToTable("english_topics");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Title).HasColumnName("title");
        e.Property(x => x.Kind).HasColumnName("kind");
        e.Property(x => x.Position).HasColumnName("position");
        e.Property(x => x.Studying).HasColumnName("studying");
        e.Property(x => x.CategoryId).HasColumnName("category_id");
        e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("now()");
        e.HasIndex(x => new { x.UserId, x.Position });

        // Khai quan hệ để EF biết thứ tự ghi — cùng lý do với `topic_id` ở dòng bài, chỉ
        // khác là ở đây xoá loại thì chủ đề Ở LẠI, chỉ mất nhãn.
        e.HasOne<EnglishCategory>()
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class EnglishLessonLineConfiguration : IEntityTypeConfiguration<EnglishLessonLine>
{
    public void Configure(EntityTypeBuilder<EnglishLessonLine> e)
    {
        e.ToTable("english_lesson_lines");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.TopicId).HasColumnName("topic_id");
        e.Property(x => x.Kind).HasColumnName("kind");
        e.Property(x => x.Speaker).HasColumnName("speaker");
        e.Property(x => x.En).HasColumnName("en");
        e.Property(x => x.Vi).HasColumnName("vi");
        e.Property(x => x.Position).HasColumnName("position");
        e.HasIndex(x => new { x.TopicId, x.Position });

        // Khai quan hệ dù không dùng navigation property nào. Thiếu nó thì EF KHÔNG biết
        // topic_id là khoá ngoại, nên khi lưu một chủ đề mới cùng các dòng của nó trong
        // một lượt, EF có thể chèn dòng trước chủ đề — và database từ chối. Đây là thứ
        // chỉ hỏng ở đường thành công, nên mọi test kiểm tra đầu vào vẫn xanh.
        e.HasOne<EnglishTopic>()
            .WithMany()
            .HasForeignKey(x => x.TopicId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class EnglishAttemptConfiguration : IEntityTypeConfiguration<EnglishAttempt>
{
    public void Configure(EntityTypeBuilder<EnglishAttempt> e)
    {
        e.ToTable("english_attempts");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.TopicId).HasColumnName("topic_id");
        e.Property(x => x.TopicTitle).HasColumnName("topic_title").HasDefaultValue("");
        e.Property(x => x.Vi).HasColumnName("vi");
        e.Property(x => x.Reference).HasColumnName("reference");
        e.Property(x => x.Answer).HasColumnName("answer");
        e.Property(x => x.Fixed).HasColumnName("fixed").HasDefaultValue("");
        e.Property(x => x.Note).HasColumnName("note").HasDefaultValue("");
        e.Property(x => x.Ok).HasColumnName("ok");
        e.Property(x => x.Score).HasColumnName("score");
        e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        e.HasIndex(x => new { x.UserId, x.CreatedAt });

        // Khai quan hệ để EF biết thứ tự ghi, cùng lý do với `topic_id` ở dòng bài. Khác
        // ở hành vi xoá: xoá bài học thì bản ghi lỗi Ở LẠI, chỉ mất đường về bài.
        e.HasOne<EnglishTopic>()
            .WithMany()
            .HasForeignKey(x => x.TopicId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class EnglishTenseAnswerConfiguration : IEntityTypeConfiguration<EnglishTenseAnswer>
{
    public void Configure(EntityTypeBuilder<EnglishTenseAnswer> e)
    {
        e.ToTable("english_tense_answers");

        // Khoá chính hai cột, khớp db/029. Không phải vì sợ uuid trùng: một bản client sinh
        // khoá không ngẫu nhiên thì với khoá chỉ có `id`, người thứ hai gửi lên sẽ đụng dòng
        // của người thứ nhất và nhận 500.
        e.HasKey(x => new { x.UserId, x.Id });

        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.Part).HasColumnName("part").HasDefaultValue(EnglishTenseAnswer.Tense);
        e.Property(x => x.ItemId).HasColumnName("item_id");
        e.Property(x => x.TenseId).HasColumnName("tense_id");
        e.Property(x => x.Ok).HasColumnName("ok");
        e.Property(x => x.Mode).HasColumnName("mode").HasDefaultValue(EnglishTenseAnswer.Choose);
        e.Property(x => x.AnsweredAt).HasColumnName("answered_at");
        e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");

        // Mọi lời gọi đọc thống kê đều lọc theo (user_id, part) — xem db/030.
        e.HasIndex(x => new { x.UserId, x.Part });
        e.HasIndex(x => new { x.UserId, x.ItemId });
        e.HasIndex(x => new { x.UserId, x.AnsweredAt });

        // ⚠️ KHÔNG khai quan hệ nào tới bộ đề: bộ đề nằm trong code của client, ở đây không
        // có bảng câu hỏi để trỏ tới. Xem db/029.
    }
}

public sealed class EnglishSrsCardConfiguration : IEntityTypeConfiguration<EnglishSrsCard>
{
    public void Configure(EntityTypeBuilder<EnglishSrsCard> e)
    {
        e.ToTable("english_srs_cards");

        // Khoá chính hai cột, khớp db/032: khoá chỉ có `card_id` thì hai người học cùng một
        // cụm từ sẽ đụng nhau.
        e.HasKey(x => new { x.UserId, x.CardId });

        e.Property(x => x.UserId).HasColumnName("user_id");
        e.Property(x => x.CardId).HasColumnName("card_id");
        e.Property(x => x.Front).HasColumnName("front");
        e.Property(x => x.Back).HasColumnName("back");
        e.Property(x => x.TopicTitle).HasColumnName("topic_title").HasDefaultValue("");
        e.Property(x => x.Due).HasColumnName("due");
        e.Property(x => x.IntervalDays).HasColumnName("interval_days").HasDefaultValue(0);
        e.Property(x => x.Ease).HasColumnName("ease").HasDefaultValue(EnglishSrsCard.DefaultEase);
        e.Property(x => x.Reps).HasColumnName("reps").HasDefaultValue(0);
        e.Property(x => x.Lapses).HasColumnName("lapses").HasDefaultValue(0);
        e.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("now()");

        // Phép đọc chính: "hôm nay có thẻ nào tới hạn".
        e.HasIndex(x => new { x.UserId, x.Due });
    }
}
