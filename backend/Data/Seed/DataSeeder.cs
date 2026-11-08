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
                Id = 1,
                RoleName = "Admin"
            },
            // Id 2 (Seller) đã gỡ (user s13: role = Admin / Customer / Warehouse; marketplace hoãn)
            new Role
            {
                Id = 3,
                RoleName = "Customer"
            },
            // Nhân viên kho: chỉ thao tác kho được phân công (UserWarehouses, api/admin/warehouse-staff)
            new Role
            {
                Id = 4,
                RoleName = "Warehouse"
            },
            // Nhân viên cửa hàng (POS, design/pos.md H4): chỉ bán / quản lý ở cửa hàng được phân công (UserStores)
            new Role
            {
                Id = 5,
                RoleName = "Cashier"
            },
            new Role
            {
                Id = 6,
                RoleName = "StoreManager"
            },
            // s15v E6c: kế toán — duyệt hồ sơ hóa đơn (khác người khai), xử lý hóa đơn điện tử
            new Role
            {
                Id = 7,
                RoleName = "Accountant"
            },
            // s15v F&B 2b (BK4): nhân viên bếp / pha chế (phiếu bếp theo cửa hàng được phân công)
            new Role
            {
                Id = 8,
                RoleName = "Kitchen"
            },
            // s15v DineIn (TB6 a): nhân viên phục vụ — mở / chuyển / gộp bàn, gọi món, báo đã mang ra; không thu tiền
            new Role
            {
                Id = 9,
                RoleName = "Waiter"
            }
        );


        // =========================================================
        // USER
        // =========================================================

        // Không lưu mật khẩu (kể cả hash) trong seed/migration: "!" = khoá đăng nhập.
        // Development: DemoUserPasswordSeeder đặt mật khẩu từ user-secrets "DevSeed:DemoUserPassword".
        modelBuilder.Entity<User>().HasData(
            new User
            {
                Id = 1,
                UserName = "admin",
                Email = "admin@gmail.com",
                HashedPassword = PasswordHashing.DisabledPasswordMarker,
                RoleID = 1,
            },
            new User
            {
                Id = 2,
                UserName = "customer02",
                Email = "customer02@gmail.com",
                HashedPassword = PasswordHashing.DisabledPasswordMarker,
                RoleID = 3,
            },
            new User
            {
                Id = 3,
                UserName = "minh",
                Email = "minh@gmail.com",
                HashedPassword = PasswordHashing.DisabledPasswordMarker,
                RoleID = 3,
            }
        );


        // =========================================================
        // CATEGORY
        // =========================================================

        modelBuilder.Entity<Category>().HasData(
            new Category
            {
                Id = 1,
                CategoryName = "Điện thoại",
                CategoryDescription = "Điện thoại và smartphone"
            },
            new Category
            {
                Id = 2,
                CategoryName = "Laptop",
                CategoryDescription = "Laptop và máy tính xách tay"
            },
            new Category
            {
                Id = 3,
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
                Id = 1,
                WarehouseName = "Kho Hồ Chí Minh",
                AddressDetail = "Quận 7, TP. Hồ Chí Minh",
                CountryId = CountrySeedData.VietnamId,
                IsActive = true,
                ProvinceId = null
            },
            new Warehouse
            {
                Id = 2,
                WarehouseName = "Kho Hà Nội",
                AddressDetail = "Cầu Giấy, Hà Nội",
                CountryId = CountrySeedData.VietnamId,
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
                Id = 1,
                UserId = 3,
                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",

                CountryId = CountrySeedData.VietnamId,
                StateProvince = "Ho Chi Minh",
                City = "Ho Chi Minh City",
                PostalCode = "700000",

                ProvinceName = "Hồ Chí Minh",
                WardName = string.Empty,

                AddressDetail = "123 Nguyễn Hữu Thọ, Quận 7",
                IsDefault = true
            },
            new UserAddress
            {
                Id = 2,
                UserId = 3,
                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",

                CountryId = CountrySeedData.VietnamId,
                StateProvince = "Ha Noi",
                City = "Ha Noi",
                PostalCode = "100000",

                ProvinceName = "Hà Nội",
                WardName = string.Empty,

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
                Id = 1,
                ProductName = "iPhone 15",
                Description = "Apple iPhone 15",
                CategoryID = 1,
                IsActive = true
            },
            new Product
            {
                Id = 2,
                ProductName = "Samsung Galaxy S24",
                Description = "Samsung Galaxy S24",
                CategoryID = 1,
                IsActive = true
            },
            new Product
            {
                Id = 3,
                ProductName = "MacBook Air M3",
                Description = "Apple MacBook Air M3",
                CategoryID = 2,
                IsActive = true
            }
        );


        // =========================================================
        // PRODUCT OPTIONS
        // =========================================================

        modelBuilder.Entity<ProductOptions>().HasData(
            new ProductOptions
            {
                Id = 1,
                ProductID = 1,
                OptionName = "Màu sắc"
            },
            new ProductOptions
            {
                Id = 2,
                ProductID = 1,
                OptionName = "Dung lượng"
            },
            new ProductOptions
            {
                Id = 3,
                ProductID = 2,
                OptionName = "Màu sắc"
            },
            new ProductOptions
            {
                Id = 4,
                ProductID = 2,
                OptionName = "Dung lượng"
            },
            new ProductOptions
            {
                Id = 5,
                ProductID = 3,
                OptionName = "RAM"
            },
            new ProductOptions
            {
                Id = 6,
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
                Id = 1,
                ProductOptionID = 1,
                Value = "Đen"
            },
            new OptionValue
            {
                Id = 2,
                ProductOptionID = 1,
                Value = "Xanh"
            },

            // iPhone 15 - Storage
            new OptionValue
            {
                Id = 3,
                ProductOptionID = 2,
                Value = "128GB"
            },
            new OptionValue
            {
                Id = 4,
                ProductOptionID = 2,
                Value = "256GB"
            },

            // S24 - Color
            new OptionValue
            {
                Id = 5,
                ProductOptionID = 3,
                Value = "Đen"
            },
            new OptionValue
            {
                Id = 6,
                ProductOptionID = 3,
                Value = "Tím"
            },

            // S24 - Storage
            new OptionValue
            {
                Id = 7,
                ProductOptionID = 4,
                Value = "128GB"
            },
            new OptionValue
            {
                Id = 8,
                ProductOptionID = 4,
                Value = "256GB"
            },

            // MacBook - RAM
            new OptionValue
            {
                Id = 9,
                ProductOptionID = 5,
                Value = "8GB"
            },
            new OptionValue
            {
                Id = 10,
                ProductOptionID = 5,
                Value = "16GB"
            },

            // MacBook - Storage
            new OptionValue
            {
                Id = 11,
                ProductOptionID = 6,
                Value = "256GB"
            },
            new OptionValue
            {
                Id = 12,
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
                Id = 1,
                ProductID = 1,
                SKU = "IP15-BLK-128",
                Price = 18990000,
                SoldQuantity = 15,
                IsActive = true
            },
            new ProductVariants
            {
                Id = 2,
                ProductID = 1,
                SKU = "IP15-BLU-256",
                Price = 20990000,
                SoldQuantity = 8,
                IsActive = true
            },
            new ProductVariants
            {
                Id = 3,
                ProductID = 2,
                SKU = "S24-BLK-128",
                Price = 17990000,
                SoldQuantity = 12,
                IsActive = true
            },
            new ProductVariants
            {
                Id = 4,
                ProductID = 2,
                SKU = "S24-PUR-256",
                Price = 19490000,
                SoldQuantity = 5,
                IsActive = true
            },
            new ProductVariants
            {
                Id = 5,
                ProductID = 3,
                SKU = "MBA-M3-8-256",
                Price = 25990000,
                SoldQuantity = 4,
                IsActive = true
            }
        );


        // =========================================================
        // PRODUCT VARIANT VALUES
        // =========================================================

        modelBuilder.Entity<ProductVariantValue>().HasData(

            // iPhone 15 Black 128GB
            new ProductVariantValue
            {
                Id = 1,
                ProductVariantID = 1,
                OptionValueID = 1
            },
            new ProductVariantValue
            {
                Id = 2,
                ProductVariantID = 1,
                OptionValueID = 3
            },

            // iPhone 15 Blue 256GB
            new ProductVariantValue
            {
                Id = 3,
                ProductVariantID = 2,
                OptionValueID = 2
            },
            new ProductVariantValue
            {
                Id = 4,
                ProductVariantID = 2,
                OptionValueID = 4
            },

            // S24 Black 128GB
            new ProductVariantValue
            {
                Id = 5,
                ProductVariantID = 3,
                OptionValueID = 5
            },
            new ProductVariantValue
            {
                Id = 6,
                ProductVariantID = 3,
                OptionValueID = 7
            },

            // S24 Purple 256GB
            new ProductVariantValue
            {
                Id = 7,
                ProductVariantID = 4,
                OptionValueID = 6
            },
            new ProductVariantValue
            {
                Id = 8,
                ProductVariantID = 4,
                OptionValueID = 8
            },

            // MacBook M3 8GB 256GB
            new ProductVariantValue
            {
                Id = 9,
                ProductVariantID = 5,
                OptionValueID = 9
            },
            new ProductVariantValue
            {
                Id = 10,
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
                Id = 1,
                ProductID = 1,
                ProductVariantID = 1,
                ImageUrl = "https://placehold.co/600x600?text=iPhone+15",
                PublicId = "seed/iphone15",
                IsPrimary = true,
                DisplayOrder = 1
            },
            new ProductImage
            {
                Id = 2,
                ProductID = 2,
                ProductVariantID = 3,
                ImageUrl = "https://placehold.co/600x600?text=Galaxy+S24",
                PublicId = "seed/galaxy-s24",
                IsPrimary = true,
                DisplayOrder = 1
            },
            new ProductImage
            {
                Id = 3,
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
                Id = 1,
                ProductVariantID = 1,
                WarehouseID = 1,
                OnHand = 50,
                ReservedQuantity = 5
            },
            new Stock
            {
                Id = 2,
                ProductVariantID = 2,
                WarehouseID = 1,
                OnHand = 30,
                ReservedQuantity = 2
            },
            new Stock
            {
                Id = 3,
                ProductVariantID = 3,
                WarehouseID = 2,
                OnHand = 25,
                ReservedQuantity = 3
            },
            new Stock
            {
                Id = 4,
                ProductVariantID = 4,
                WarehouseID = 2,
                OnHand = 15,
                ReservedQuantity = 1
            },
            new Stock
            {
                Id = 5,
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
                Id = 1,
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
                Id = 1,
                CartID = 1,
                ProductVariantID = 1,
                Quantity = 2
            },
            new CartItem
            {
                Id = 2,
                CartID = 1,
                ProductVariantID = 5,
                Quantity = 1
            }
        );


        // =========================================================
        // SHIPPING METHOD
        // =========================================================

        // Các loại phương thức pipeline checkout sử dụng:
        // Economy (mặc định), Fastest, Superfast (giới hạn khoảng cách + số ngày giao).
        modelBuilder.Entity<ShippingMethod>().HasData(
            new ShippingMethod
            {
                Id = 1,
                Name = "Tiết kiệm",
                Description = "Giao hàng tiết kiệm",
                ShipmentMethodType = ShippingMethodType.Economy,
                MaxDeliveryDates = 5,
                IsActive = true,
                IsDefault = true
            },
            new ShippingMethod
            {
                Id = 2,
                Name = "Giao nhanh",
                Description = "Giao hàng nhanh",
                ShipmentMethodType = ShippingMethodType.Fastest,
                MaxDeliveryDates = 2,
                IsActive = true,
                IsDefault = false
            },
            new ShippingMethod
            {
                Id = 3,
                Name = "Hỏa tốc",
                Description = "Giao hỏa tốc trong ngày",
                ShipmentMethodType = ShippingMethodType.Superfast,
                MaxDeliveryDates = 1,
                MaxDistance = 20,
                IsActive = true,
                IsDefault = false
            },
            // s15v CC1a: nhận tại cửa hàng (không carrier, phí 0; chỉ có khi khách chọn cửa hàng ở checkout)
            new ShippingMethod
            {
                Id = 4,
                Name = "Nhận tại cửa hàng",
                Description = "Khách đến cửa hàng nhận hàng",
                ShipmentMethodType = ShippingMethodType.StorePickup,
                MaxDeliveryDates = 0,
                IsActive = true,
                IsDefault = false
            }
        );


        // =========================================================
        // SHIPMENT PROVIDER
        // =========================================================

        modelBuilder.Entity<ShipmentProvider>().HasData(
            new ShipmentProvider
            {
                Id = 1,
                ShipmentProviderCode = "GHN",
                ShipmentProviderName = "Giao Hàng Nhanh",
                IsActive = true
            },
            // Chưa có adapter: chỉ là danh mục dự kiến, không được dùng (IsActive = false)
            new ShipmentProvider
            {
                Id = 2,
                ShipmentProviderCode = "GHTK",
                ShipmentProviderName = "Giao Hàng Tiết Kiệm",
                IsActive = false
            },
            // Adapter EasyPost: tuyến quốc tế (không phục vụ VN→VN, xem EasyPostProvider.SupportsRoute)
            new ShipmentProvider
            {
                Id = 3,
                ShipmentProviderCode = "EasyPost",
                ShipmentProviderName = "EasyPost (quốc tế)",
                IsActive = true
            },
            // Adapter Lalamove: giao nhanh nội thành bằng tài xế (lô một kiện, cần tọa độ). Tắt tới khi shop có khóa API và bật
            new ShipmentProvider
            {
                Id = 4,
                ShipmentProviderCode = "Lalamove",
                ShipmentProviderName = "Lalamove (giao nhanh nội thành)",
                IsActive = false
            }
        );


        // =========================================================
        // PAYMENT METHOD
        // =========================================================

        modelBuilder.Entity<PaymentMethods>().HasData(
            new PaymentMethods
            {
                Id = 1,
                // Tên hiển thị cho khách (checkout, đơn hàng, hóa đơn): tiếng Việt như các phương thức khác
                PaymentName = "Thanh toán khi nhận hàng (COD)",
                PaymentCode = "COD",
                PaymentMethodType = PaymentMethodType.Cod,
                isActive = true
            },
            new PaymentMethods
            {
                Id = 2,
                PaymentName = "VNPay",
                PaymentCode = "VNPAY",
                PaymentMethodType = PaymentMethodType.Online,
                isActive = true
            },
            new PaymentMethods
            {
                Id = 3,
                PaymentName = "MoMo",
                PaymentCode = "MOMO",
                PaymentMethodType = PaymentMethodType.Online,
                // Chưa có tích hợp MoMo: bật lại khi có provider
                isActive = false
            },
            // POS (bán tại cửa hàng): chỉ dùng ở quầy (PaymentMethodRules.IsForChannel)
            new PaymentMethods
            {
                Id = 4,
                PaymentName = "Tiền mặt tại quầy",
                PaymentCode = "CASH",
                PaymentMethodType = PaymentMethodType.Cash,
                isActive = true
            },
            new PaymentMethods
            {
                Id = 5,
                PaymentName = "Chuyển khoản tại quầy",
                PaymentCode = "BANK_TRANSFER",
                PaymentMethodType = PaymentMethodType.BankTransfer,
                isActive = true
            },
            // s15v: đổi hàng tại quầy (bù trừ, hệ thống tự tạo; không phương thức nào cho khách chọn)
            new PaymentMethods
            {
                Id = 6,
                PaymentName = "Bù trừ hàng đổi tại quầy",
                PaymentCode = "EXCHANGE_CREDIT",
                PaymentMethodType = PaymentMethodType.ExchangeCredit,
                isActive = true
            },
            // s15v CC1a: đơn online nhận tại cửa hàng, khách trả khi nhận (PaymentMethodRules.IsForCheckout)
            new PaymentMethods
            {
                Id = 7,
                PaymentName = "Trả tiền khi nhận tại cửa hàng",
                PaymentCode = "PAY_AT_STORE",
                PaymentMethodType = PaymentMethodType.PayAtStore,
                isActive = true
            },
            // DineIn 2e-2: trừ cọc đặt bàn vào hóa đơn bàn (hệ thống tự tạo)
            new PaymentMethods
            {
                Id = 8,
                PaymentName = "Trừ cọc đặt bàn",
                PaymentCode = "RESERVATION_DEPOSIT",
                PaymentMethodType = PaymentMethodType.ReservationDeposit,
                isActive = true
            }
        );


        // =========================================================
        // ORDER
        // =========================================================

        modelBuilder.Entity<Order>().HasData(
            new Order
            {
                Id = 1,
                UserID = 3,
                OrderFulfillmentStatus = OrderFulfillmentStatus.PendingConfirmation,
                PaymentStatus = PaymentStatus.Pending,

                SubTotal = 18990000,
                ShippingFee = 30000,
                DiscountAmount = 0,
                TotalAmount = 19020000,

                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",
                ShippingAddress =
                    "123 Nguyễn Hữu Thọ, Quận 7, TP. Hồ Chí Minh",
                ShippingAddressDetail = "123 Nguyễn Hữu Thọ, Quận 7",
                ShippingProvinceName = "Hồ Chí Minh",
                ShippingCity = "Ho Chi Minh City",
                ShippingStateProvince = "Ho Chi Minh",
                ShippingPostalCode = "700000",
                ShippingCountryId = CountrySeedData.VietnamId,
                Currency = "VND",

                ShippingMethodId = 1,

                CreatedAt = new DateTime(2026, 8, 18, 9, 0, 0),
                UpdatedAt = new DateTime(2026, 8, 18, 9, 0, 0)
            },

            new Order
            {
                Id = 2,
                UserID = 3,
                OrderFulfillmentStatus = OrderFulfillmentStatus.Confirmed,
                PaymentStatus = PaymentStatus.Paid,

                SubTotal = 17990000,
                ShippingFee = 30000,
                DiscountAmount = 500000,
                TotalAmount = 17520000,

                ReceiverName = "Nguyễn Minh",
                ReceiverPhone = "0900000001",
                ShippingAddress =
                    "123 Nguyễn Hữu Thọ, Quận 7, TP. Hồ Chí Minh",
                ShippingAddressDetail = "123 Nguyễn Hữu Thọ, Quận 7",
                ShippingProvinceName = "Hồ Chí Minh",
                ShippingCity = "Ho Chi Minh City",
                ShippingStateProvince = "Ho Chi Minh",
                ShippingPostalCode = "700000",
                ShippingCountryId = CountrySeedData.VietnamId,
                Currency = "VND",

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
                Id = 1,
                OrderID = 1,
                ProductVariantID = 1,
                Quantity = 1,
                WarehouseId = 1,
                UnitPrice = 18990000
            },

            new OrderItem
            {
                Id = 2,
                OrderID = 2,
                ProductVariantID = 3,
                Quantity = 1,
                WarehouseId = 2,
                UnitPrice = 17990000
            }
        );


        // =========================================================
        // PAYMENT
        // =========================================================

        modelBuilder.Entity<Payment>().HasData(
            new Payment
            {
                Id = 1,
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
                Id = 2,
                PaymentMethodId = 2,
                ProviderTransactionId = "VNPAY-SEED-0001",
                PaymentStatus = PaymentStatus.Paid,
                OrderId = 2,
                Amount = 17520000,
                PaidAt = new DateTime(2026, 8, 17, 14, 10, 0),
                CreatedAt = new DateTime(2026, 8, 17, 14, 0, 0)
            }
        );


    }
}