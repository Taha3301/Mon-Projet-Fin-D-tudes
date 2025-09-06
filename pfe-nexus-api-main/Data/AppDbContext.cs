using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Models;

namespace PfeNexusApi.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ✅ Unique constraints
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasIndex(u => u.ApiKey)
                .IsUnique();

            modelBuilder.Entity<Entreprise>()
                .HasIndex(e => e.TaxId)
                .IsUnique();

            // ✅ Ensure SKU is unique
            modelBuilder.Entity<Product>()
                .HasIndex(p => p.SKU)
                .IsUnique();

            // ✅ Configure ProductCharacteristic
            modelBuilder.Entity<ProductCharacteristic>()
                .HasOne(pc => pc.Product)
                .WithMany(p => p.Characteristics)
                .HasForeignKey(pc => pc.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relationships

            // ✅ Ensure `CreatedAt` is always filled for `EntrepriseAdmins`
            modelBuilder.Entity<EntrepriseAdmin>()
                .Property(ea => ea.CreatedAt)
                .HasDefaultValueSql("NOW()"); // Auto-fill `CreatedAt`

            modelBuilder.Entity<Product>()
                .HasOne(p => p.Entreprise)
                .WithMany(e => e.Products)
                .HasForeignKey(p => p.EntrepriseId)
                .OnDelete(DeleteBehavior.Cascade) // ❗ Products should be deleted if Entreprise is deleted
                .IsRequired();

            modelBuilder.Entity<EntrepriseAdmin>()
                .HasOne(ea => ea.Entreprise)
                .WithMany(e => e.EntrepriseAdmins)
                .HasForeignKey(ea => ea.EntrepriseId)
                .OnDelete(DeleteBehavior.Restrict); // ❗ Prevent accidental deletion of Entreprises

            modelBuilder.Entity<EntrepriseAdmin>()
                .HasOne(ea => ea.User)
                .WithMany()
                .HasForeignKey(ea => ea.UserId)
                .OnDelete(DeleteBehavior.Cascade); // ❗ If user is deleted, remove them from `EntrepriseAdmins`

            // ✅ One-to-Many: Domain → Categories
            modelBuilder.Entity<Category>()
                .HasOne(c => c.Domain)
                .WithMany(d => d.Categories)
                .HasForeignKey(c => c.DomainId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ One-to-Many: Category → Products
            modelBuilder.Entity<Product>()
                .HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Cascade);
            //////////////
            // ✅ Wishlist Table - User & Product Relationship
            modelBuilder.Entity<WishlistItem>()
                 .HasOne(w => w.User)
                 .WithMany(u => u.WishlistItems)
                 .HasForeignKey(w => w.UserId)
                 .OnDelete(DeleteBehavior.Cascade); // ✅ Ensure correct relationship

            modelBuilder.Entity<WishlistItem>()
                .HasOne(w => w.Product)
                .WithMany(p => p.WishlistItems)
                .HasForeignKey(w => w.ProductId)
                .OnDelete(DeleteBehavior.Cascade); // ✅ Ensure correct relationship
                                                   // ✅ Relation entre Cart et User
            modelBuilder.Entity<User>()
              .HasOne(u => u.Cart)
              .WithOne(c => c.User)
              .HasForeignKey<Cart>(c => c.UserId); // ✅ Foreign key

            // ✅ Relation entre CartItem et Cart
            modelBuilder.Entity<CartItem>()
                .HasOne(ci => ci.Cart)
                .WithMany(c => c.CartItems)
                .HasForeignKey(ci => ci.CartId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation entre CartItem et Product
            modelBuilder.Entity<CartItem>()
                .HasOne(ci => ci.Product)
                .WithMany()
                .HasForeignKey(ci => ci.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation entre Order et User
            modelBuilder.Entity<Order>()
                .HasOne(o => o.User)
                .WithMany(u => u.Orders)
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.Cascade); // ✅ If User is deleted, delete related Orders

            // ✅ Ensure Order.Status defaults to Pending
            modelBuilder.Entity<Order>()
                .Property(o => o.Status)
                .HasDefaultValue(OrderStatus.Pending);

            // ✅ Relation between Order and ShippingAddress
            modelBuilder.Entity<Order>()
                .HasOne(o => o.ShippingAddress)
                .WithOne(sa => sa.Order)
                .HasForeignKey<ShippingAddress>(sa => sa.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation entre OrderItem et Order
            modelBuilder.Entity<OrderItem>()
                .HasOne(oi => oi.Order)
                .WithMany(o => o.OrderItems)
                .HasForeignKey(oi => oi.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation entre OrderItem et Product
            modelBuilder.Entity<OrderItem>()
                .HasOne(oi => oi.Product)
                .WithMany()
                .HasForeignKey(oi => oi.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation: SubOrder → Order (GlobalOrder)
            modelBuilder.Entity<SubOrder>()
                .HasOne(so => so.GlobalOrder)
                .WithMany(o => o.SubOrders) // you'll need to add List<SubOrder> in Order.cs
                .HasForeignKey(so => so.GlobalOrderId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation: SubOrder → Entreprise
            modelBuilder.Entity<SubOrder>()
                .HasOne(so => so.Entreprise)
                .WithMany()
                .HasForeignKey(so => so.EntrepriseId)
                .OnDelete(DeleteBehavior.Restrict); // to avoid deleting entreprise accidentally

            // ✅ Relation: Facture → SubOrder
            modelBuilder.Entity<Facture>()
                .HasOne(f => f.SubOrder)
                .WithOne(so => so.Facture) // one facture per suborder
                .HasForeignKey<Facture>(f => f.SubOrderId)
                .OnDelete(DeleteBehavior.Cascade);

            // ✅ Relation entre OrderItem et SubOrder
            modelBuilder.Entity<OrderItem>()
                .HasOne(oi => oi.SubOrder)
                .WithMany(so => so.OrderItems) // ✅ use the navigation property
                .HasForeignKey(oi => oi.SubOrderId)
                .OnDelete(DeleteBehavior.Restrict); // optional, prevents cascade delete


            modelBuilder.Entity<FactureSequence>()
                .HasIndex(fs => new { fs.EntrepriseId, fs.Date })
                .IsUnique();

            modelBuilder.Entity<Review>()
                .HasOne(r => r.User)
                .WithMany() // or .WithMany(u => u.Reviews) if added to User model
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Review>()
                .HasOne(r => r.Product)
                .WithMany(p => p.Reviews) // Add `List<Review>` in Product.cs
                .HasForeignKey(r => r.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<Facture>()
    .HasIndex(f => f.SubOrderId)
    .IsUnique();

            // Configure relationships
            modelBuilder.Entity<ChatMessage>()
                .HasOne(cm => cm.Sender)
                .WithMany()
                .HasForeignKey(cm => cm.SenderId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatMessage>()
                .HasOne(cm => cm.Receiver)
                .WithMany()
                .HasForeignKey(cm => cm.ReceiverId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatMessage>()
                .HasOne(cm => cm.Entreprise)
                .WithMany()
                .HasForeignKey(cm => cm.EntrepriseId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatMessage>()
                .HasOne(cm => cm.Product)
                .WithMany()
                .HasForeignKey(cm => cm.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            // Add BankTransfer DbSet
            modelBuilder.Entity<BankTransfer>()
                .HasOne(bt => bt.Facture)
                .WithMany()
                .HasForeignKey(bt => bt.FactureId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configure ProductAvailabilitySubscription
            modelBuilder.Entity<ProductAvailabilitySubscription>()
                .HasOne(pas => pas.Product)
                .WithMany()
                .HasForeignKey(pas => pas.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ProductAvailabilitySubscription>()
                .HasOne(pas => pas.User)
                .WithMany()
                .HasForeignKey(pas => pas.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Make ProductId and UserId combination unique
            modelBuilder.Entity<ProductAvailabilitySubscription>()
                .HasIndex(pas => new { pas.ProductId, pas.UserId })
                .IsUnique();

            // Configure EntrepriseFollower
            modelBuilder.Entity<EntrepriseFollower>()
                .HasOne(ef => ef.User)
                .WithMany(u => u.FollowedEntreprises)
                .HasForeignKey(ef => ef.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<EntrepriseFollower>()
                .HasOne(ef => ef.Entreprise)
                .WithMany(e => e.Followers)
                .HasForeignKey(ef => ef.EntrepriseId)
                .OnDelete(DeleteBehavior.Cascade);

            // Make UserId and EntrepriseId combination unique to prevent duplicate follows
            modelBuilder.Entity<EntrepriseFollower>()
                .HasIndex(ef => new { ef.UserId, ef.EntrepriseId })
                .IsUnique();
        }

        // ✅ Database Tables
        public DbSet<Review> Reviews { get; set; }
        public DbSet<Domain> Domaines { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Entreprise> Entreprises { get; set; }
        public DbSet<EntrepriseAdmin> EntrepriseAdmins { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<ProductCharacteristic> ProductCharacteristics { get; set; }
        public DbSet<WishlistItem> WishlistItems { get; set; }
        public DbSet<Cart> Carts { get; set; }
        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }
        public DbSet<VerificationCode> VerificationCodes { get; set; }
        public DbSet<ShippingAddress> ShippingAddresses { get; set; }
        public DbSet<SubOrder> SubOrders { get; set; }
        public DbSet<Facture> Factures { get; set; }
        public DbSet<FactureSequence> FactureSequences { get; set; }
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<WishlistItem> Wishlist { get; set; }
        public DbSet<Advertisement> Advertisements { get; set; }
        public DbSet<BankTransfer> BankTransfers { get; set; }
        public DbSet<Devis> Devis { get; set; }
        public DbSet<DevisItem> DevisItems { get; set; }
        public DbSet<DevisSequence> DevisSequences { get; set; }
        public DbSet<PasswordResetToken> PasswordResetTokens { get; set; }
        public DbSet<ProductAvailabilitySubscription> ProductAvailabilitySubscriptions { get; set; }
        public DbSet<EntrepriseFollower> EntrepriseFollowers { get; set; }
        public DbSet<UserNotification> UserNotifications { get; set; }
        public DbSet<ProductView> ProductViews { get; set; }
        public DbSet<CommissionLog> CommissionLogs { get; set; }
        public DbSet<AdRequest> AdRequests { get; set; }
        public DbSet<Newsletter> Newsletters { get; set; }
        public DbSet<CategoryCharacteristicKey> CategoryCharacteristicKeys { get; set; }
    }
}