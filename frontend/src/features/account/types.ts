// Địa chỉ giao hàng của khách đúng như backend trả (GET /api/UserAddress).

export type UserAddress = {
  addressID: number;
  receiverName: string;
  receiverPhone: string;
  countryName: string;
  countryId: number;
  provinceId: number | null;
  wardId: number | null;
  firstUnitName: string | null;
  secondUnitName: string | null;
  stateProvince: string | null;
  city: string | null;
  addressDetail: string;
  postalCode: string | null;
  isDefault: boolean;
};
