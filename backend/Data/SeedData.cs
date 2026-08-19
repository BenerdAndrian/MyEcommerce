using es;
using ef;
using Microsoft.EntityFrameworkCore;

public static class SeedData
{
    public static void Seed(ModelBuilder modelBuilder)
    {
        // =========================================================
        // ROLE
        // =========================================================

        modelBuilder.Entity<Role>().HasData(
            new Role
            {
                RoleID = 1,
                RoleName = "Admin"
            },
            new Role
            {
                RoleID = 2,
                RoleName = "Seller"
            },
            new Role
            {
                RoleID = 3,
                RoleName = "Customer"
            }
        );


        // =========================================================
        // USER
        // =========================================================

        modelBuilder.Entity<User>().HasData(
            new User
            {
                UserID = 1,
                UserName = "admin",
                Email = "admin@gmail.com",
                HashedPassword = "123456",
                RoleID = 1,
            },
            new User
            {
                UserID = 2,
                UserName = "seller01",
                Email = "seller@gmail.com",
                HashedPassword = "123456",
                RoleID = 2,
            },
            new User
            {
                UserID = 3,
                UserName = "minh",
                Email = "minh@gmail.com",
                HashedPassword = "123456",
                RoleID = 3,
            }
        );


        // =========================================================
        // CATEGORY
        // =========================================================

        modelBuilder.Entity<Category>().HasData(
            new Category
            {
                CategoryID = 1,
                CategoryName = "Điện thoại",
                CategoryDescription = "Điện thoại và smartphone"
            },
            new Category
            {
                CategoryID = 2,
                CategoryName = "Laptop",
                CategoryDescription = "Laptop và máy tính xách tay"
            },
            new Category
            {
                CategoryID = 3,
                CategoryName = "Tai nghe",
                CategoryDescription = "Tai nghe có dây và không dây"
            }
        );


        // =========================================================
        // WAREHOUSE
        // =========================================================

        modelBuilder.Entity<Warehouse>().HasData(
            new Warehouse
            {
                WarehouseID = 1,
                WarehouseName = "Kho Hồ Chí Minh",
                WarehouseAddress = "Quận 7, TP. Hồ Chí Minh",
                IsActive = true,
                ProvinceId = null
            },
            new Warehouse
            {
                WarehouseID = 2,
                WarehouseName = "Kho Hà Nội",
                WarehouseAddress = "Cầu Giấy, Hà Nội",
                IsActive = true,
                ProvinceId = null
            }
        );


        // =========================================================
        // USER ADDRESS
        // =========================================================

        modelBuilder.Entity<UserAddress>().HasData(
            new UserAddress
            {
                AddressID = 1,
                UserID = 3,
                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",

                CountryName = "Vietnam",
                StateProvince = "Ho Chi Minh",
                City = "Ho Chi Minh City",
                PostalCode = "700000",

                ProvinceID = null,
                WardID = null,

                AddressDetail = "123 Nguyễn Hữu Thọ, Quận 7",
                IsDefault = true
            },
            new UserAddress
            {
                AddressID = 2,
                UserID = 3,
                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",

                CountryName = "Vietnam",
                StateProvince = "Ha Noi",
                City = "Ha Noi",
                PostalCode = "100000",

                ProvinceID = null,
                WardID = null,

                AddressDetail = "25 Cầu Giấy, Hà Nội",
                IsDefault = false
            }
        );


        // =========================================================
        // PRODUCT
        // =========================================================

        modelBuilder.Entity<Product>().HasData(
            new Product
            {
                ProductID = 1,
                ProductName = "iPhone 15",
                Description = "Apple iPhone 15",
                CategoryID = 1
            },
            new Product
            {
                ProductID = 2,
                ProductName = "Samsung Galaxy S24",
                Description = "Samsung Galaxy S24",
                CategoryID = 1
            },
            new Product
            {
                ProductID = 3,
                ProductName = "MacBook Air M3",
                Description = "Apple MacBook Air M3",
                CategoryID = 2
            }
        );


        // =========================================================
        // PRODUCT OPTIONS
        // =========================================================

        modelBuilder.Entity<ProductOptions>().HasData(
            new ProductOptions
            {
                ProductOptionID = 1,
                ProductID = 1,
                OptionName = "Màu sắc"
            },
            new ProductOptions
            {
                ProductOptionID = 2,
                ProductID = 1,
                OptionName = "Dung lượng"
            },
            new ProductOptions
            {
                ProductOptionID = 3,
                ProductID = 2,
                OptionName = "Màu sắc"
            },
            new ProductOptions
            {
                ProductOptionID = 4,
                ProductID = 2,
                OptionName = "Dung lượng"
            },
            new ProductOptions
            {
                ProductOptionID = 5,
                ProductID = 3,
                OptionName = "RAM"
            },
            new ProductOptions
            {
                ProductOptionID = 6,
                ProductID = 3,
                OptionName = "Dung lượng"
            }
        );


        // =========================================================
        // OPTION VALUES
        // =========================================================

        modelBuilder.Entity<OptionValue>().HasData(
            // iPhone 15 - Color
            new OptionValue
            {
                OptionValueID = 1,
                ProductOptionID = 1,
                Value = "Đen"
            },
            new OptionValue
            {
                OptionValueID = 2,
                ProductOptionID = 1,
                Value = "Xanh"
            },

            // iPhone 15 - Storage
            new OptionValue
            {
                OptionValueID = 3,
                ProductOptionID = 2,
                Value = "128GB"
            },
            new OptionValue
            {
                OptionValueID = 4,
                ProductOptionID = 2,
                Value = "256GB"
            },

            // S24 - Color
            new OptionValue
            {
                OptionValueID = 5,
                ProductOptionID = 3,
                Value = "Đen"
            },
            new OptionValue
            {
                OptionValueID = 6,
                ProductOptionID = 3,
                Value = "Tím"
            },

            // S24 - Storage
            new OptionValue
            {
                OptionValueID = 7,
                ProductOptionID = 4,
                Value = "128GB"
            },
            new OptionValue
            {
                OptionValueID = 8,
                ProductOptionID = 4,
                Value = "256GB"
            },

            // MacBook - RAM
            new OptionValue
            {
                OptionValueID = 9,
                ProductOptionID = 5,
                Value = "8GB"
            },
            new OptionValue
            {
                OptionValueID = 10,
                ProductOptionID = 5,
                Value = "16GB"
            },

            // MacBook - Storage
            new OptionValue
            {
                OptionValueID = 11,
                ProductOptionID = 6,
                Value = "256GB"
            },
            new OptionValue
            {
                OptionValueID = 12,
                ProductOptionID = 6,
                Value = "512GB"
            }
        );


        // =========================================================
        // PRODUCT VARIANTS
        // =========================================================

        modelBuilder.Entity<ProductVariants>().HasData(
            new ProductVariants
            {
                ProductVariantID = 1,
                ProductID = 1,
                SKU = "IP15-BLK-128",
                Price = 18990000,
                SoldQuantity = 15
            },
            new ProductVariants
            {
                ProductVariantID = 2,
                ProductID = 1,
                SKU = "IP15-BLU-256",
                Price = 20990000,
                SoldQuantity = 8
            },
            new ProductVariants
            {
                ProductVariantID = 3,
                ProductID = 2,
                SKU = "S24-BLK-128",
                Price = 17990000,
                SoldQuantity = 12
            },
            new ProductVariants
            {
                ProductVariantID = 4,
                ProductID = 2,
                SKU = "S24-PUR-256",
                Price = 19490000,
                SoldQuantity = 5
            },
            new ProductVariants
            {
                ProductVariantID = 5,
                ProductID = 3,
                SKU = "MBA-M3-8-256",
                Price = 25990000,
                SoldQuantity = 4
            }
        );


        // =========================================================
        // PRODUCT VARIANT VALUES
        // =========================================================

        modelBuilder.Entity<ProductVariantValue>().HasData(

            // iPhone 15 Black 128GB
            new ProductVariantValue
            {
                ProductVariantValueId = 1,
                ProductVariantID = 1,
                OptionValueID = 1
            },
            new ProductVariantValue
            {
                ProductVariantValueId = 2,
                ProductVariantID = 1,
                OptionValueID = 3
            },

            // iPhone 15 Blue 256GB
            new ProductVariantValue
            {
                ProductVariantValueId = 3,
                ProductVariantID = 2,
                OptionValueID = 2
            },
            new ProductVariantValue
            {
                ProductVariantValueId = 4,
                ProductVariantID = 2,
                OptionValueID = 4
            },

            // S24 Black 128GB
            new ProductVariantValue
            {
                ProductVariantValueId = 5,
                ProductVariantID = 3,
                OptionValueID = 5
            },
            new ProductVariantValue
            {
                ProductVariantValueId = 6,
                ProductVariantID = 3,
                OptionValueID = 7
            },

            // S24 Purple 256GB
            new ProductVariantValue
            {
                ProductVariantValueId = 7,
                ProductVariantID = 4,
                OptionValueID = 6
            },
            new ProductVariantValue
            {
                ProductVariantValueId = 8,
                ProductVariantID = 4,
                OptionValueID = 8
            },

            // MacBook M3 8GB 256GB
            new ProductVariantValue
            {
                ProductVariantValueId = 9,
                ProductVariantID = 5,
                OptionValueID = 9
            },
            new ProductVariantValue
            {
                ProductVariantValueId = 10,
                ProductVariantID = 5,
                OptionValueID = 11
            }
        );


        // =========================================================
        // PRODUCT IMAGE
        // =========================================================

        modelBuilder.Entity<ProductImage>().HasData(
            new ProductImage
            {
                ProductImageID = 1,
                ProductID = 1,
                ProductVariantID = 1,
                ImageUrl = "https://placehold.co/600x600?text=iPhone+15",
                PublicId = "seed/iphone15",
                IsPrimary = true,
                DisplayOrder = 1
            },
            new ProductImage
            {
                ProductImageID = 2,
                ProductID = 2,
                ProductVariantID = 3,
                ImageUrl = "https://placehold.co/600x600?text=Galaxy+S24",
                PublicId = "seed/galaxy-s24",
                IsPrimary = true,
                DisplayOrder = 1
            },
            new ProductImage
            {
                ProductImageID = 3,
                ProductID = 3,
                ProductVariantID = 5,
                ImageUrl = "https://placehold.co/600x600?text=MacBook+Air+M3",
                PublicId = "seed/macbook-air-m3",
                IsPrimary = true,
                DisplayOrder = 1
            }
        );


        // =========================================================
        // STOCK
        // =========================================================

        modelBuilder.Entity<Stock>().HasData(
            new Stock
            {
                StockID = 1,
                ProductVariantID = 1,
                WarehouseID = 1,
                OnHand = 50,
                ReservedQuantity = 5
            },
            new Stock
            {
                StockID = 2,
                ProductVariantID = 2,
                WarehouseID = 1,
                OnHand = 30,
                ReservedQuantity = 2
            },
            new Stock
            {
                StockID = 3,
                ProductVariantID = 3,
                WarehouseID = 2,
                OnHand = 25,
                ReservedQuantity = 3
            },
            new Stock
            {
                StockID = 4,
                ProductVariantID = 4,
                WarehouseID = 2,
                OnHand = 15,
                ReservedQuantity = 1
            },
            new Stock
            {
                StockID = 5,
                ProductVariantID = 5,
                WarehouseID = 1,
                OnHand = 10,
                ReservedQuantity = 0
            }
        );


        // =========================================================
        // CART
        // =========================================================

        modelBuilder.Entity<Cart>().HasData(
            new Cart
            {
                CartID = 1,
                UserID = 3,
                CreatedAt = new DateTime(2026, 8, 15, 10, 0, 0),
                UpdatedAt = new DateTime(2026, 8, 18, 9, 0, 0)
            }
        );


        // =========================================================
        // CART ITEM
        // =========================================================

        modelBuilder.Entity<CartItem>().HasData(
            new CartItem
            {
                CartItemID = 1,
                CartID = 1,
                ProductVariantID = 1,
                Quantity = 2
            },
            new CartItem
            {
                CartItemID = 2,
                CartID = 1,
                ProductVariantID = 5,
                Quantity = 1
            }
        );


        // =========================================================
        // SHIPPING METHOD
        // =========================================================

        modelBuilder.Entity<ShippingMethod>().HasData(
            new ShippingMethod
            {
                ShipmentMethodId = 1,
                Name = "Standard",
                Description = "Giao hàng tiêu chuẩn",
                BaseFee = 30000,
                EstimatedMinDays = 3,
                EstimatedMaxDays = 5,
                isActive = true
            },
            new ShippingMethod
            {
                ShipmentMethodId = 2,
                Name = "Express",
                Description = "Giao hàng nhanh",
                BaseFee = 50000,
                EstimatedMinDays = 1,
                EstimatedMaxDays = 2,
                isActive = true
            }
        );


        // =========================================================
        // SHIPMENT PROVIDER
        // =========================================================

        modelBuilder.Entity<ShipmentProvider>().HasData(
            new ShipmentProvider
            {
                ShipmentProviderId = 1,
                ShipmentProviderCode = "GHN",
                ShipmentProviderName = "Giao Hàng Nhanh",
                IsActive = true
            },
            new ShipmentProvider
            {
                ShipmentProviderId = 2,
                ShipmentProviderCode = "GHTK",
                ShipmentProviderName = "Giao Hàng Tiết Kiệm",
                IsActive = true
            }
        );


        // =========================================================
        // PAYMENT METHOD
        // =========================================================

        modelBuilder.Entity<PaymentMethods>().HasData(
            new PaymentMethods
            {
                PaymentMethodId = 1,
                PaymentName = "Cash On Delivery",
                PaymentCode = "COD",
                isActive = true
            },
            new PaymentMethods
            {
                PaymentMethodId = 2,
                PaymentName = "VNPay",
                PaymentCode = "VNPAY",
                isActive = true
            },
            new PaymentMethods
            {
                PaymentMethodId = 3,
                PaymentName = "MoMo",
                PaymentCode = "MOMO",
                isActive = true
            }
        );


        // =========================================================
        // ORDER
        // =========================================================

        modelBuilder.Entity<Order>().HasData(
            new Order
            {
                OrderID = 1,
                UserID = 3,
                OrderState = OrderStatus.Pending,

                SubTotal = 18990000,
                ShippingFee = 30000,
                DiscountAmount = 0,
                TotalAmount = 19020000,

                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",
                ShippingAddress =
                    "123 Nguyễn Hữu Thọ, Quận 7, TP. Hồ Chí Minh",

                ShippingMethodId = 1,

                CreatedAt = new DateTime(2026, 8, 18, 9, 0, 0),
                UpdatedAt = new DateTime(2026, 8, 18, 9, 0, 0)
            },

            new Order
            {
                OrderID = 2,
                UserID = 3,
                OrderState = OrderStatus.Confirmed,

                SubTotal = 17990000,
                ShippingFee = 30000,
                DiscountAmount = 500000,
                TotalAmount = 17520000,

                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",
                ShippingAddress =
                    "123 Nguyễn Hữu Thọ, Quận 7, TP. Hồ Chí Minh",

                ShippingMethodId = 1,

                CreatedAt = new DateTime(2026, 8, 17, 14, 0, 0),
                UpdatedAt = new DateTime(2026, 8, 17, 14, 30, 0)
            }
        );


        // =========================================================
        // ORDER ITEM
        // =========================================================

        modelBuilder.Entity<OrderItem>().HasData(
            new OrderItem
            {
                OrderItemID = 1,
                OrderID = 1,
                ProductVariantID = 1,
                Quantity = 1,
                WarehouseId = 1,
                UnitPrice = 18990000
            },

            new OrderItem
            {
                OrderItemID = 2,
                OrderID = 2,
                ProductVariantID = 3,
                Quantity = 1,
                WarehouseId = 2,
                UnitPrice = 17990000
            }
        );


        // =========================================================
        // ORDER ALLOCATION
        // =========================================================

        modelBuilder.Entity<OrderAllocation>().HasData(
            new OrderAllocation
            {
                OrderAllocationId = 1,
                OrderItemId = 2,
                WarehouseId = 2,
                Quantity = 1
            }
        );


        // =========================================================
        // PAYMENT
        // =========================================================

        modelBuilder.Entity<Payment>().HasData(
            new Payment
            {
                PaymentId = 1,
                PaymentMethodId = 1,
                ProviderTransactionId = null,
                PaymentStatus = PaymentStatus.Pending,
                OrderId = 1,
                Amount = 19020000,
                PaidAt = null,
                CreatedAt = new DateTime(2026, 8, 18, 9, 0, 0)
            },

            new Payment
            {
                PaymentId = 2,
                PaymentMethodId = 2,
                ProviderTransactionId = "VNPAY-SEED-0001",
                PaymentStatus = PaymentStatus.Paid,
                OrderId = 2,
                Amount = 17520000,
                PaidAt = new DateTime(2026, 8, 17, 14, 10, 0),
                CreatedAt = new DateTime(2026, 8, 17, 14, 0, 0)
            }
        );


        // =========================================================
        // SHIPMENT
        // =========================================================

        modelBuilder.Entity<Shipment>().HasData(
            new Shipment
            {
                ShipmentId = 1,

                OrderId = 2,

                warehouseId = 2,

                ShippingMethodId = 1,

                ShipmentProviderId = 1,

                TrackingNumber = "GHN-SEED-0001",

                ShipmentStatus = ShipmentStatus.Processing,

                ShippingFee = 30000,

                CreatedAt = new DateTime(2026, 8, 17, 15, 0, 0),

                PickedUpAt = null,

                DeliveredAt = null
            }
        );
    }
}