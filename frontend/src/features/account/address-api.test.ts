import { describe, expect, it } from "vitest";
import { formatAddress, VIETNAM_COUNTRY_ID } from "./address-api";
import type { UserAddress } from "./types";

const base: UserAddress = {
  addressID: 1,
  receiverName: "Khách",
  receiverPhone: "0901234567",
  countryName: "Vietnam",
  countryId: VIETNAM_COUNTRY_ID,
  provinceId: 28,
  wardId: 2630,
  firstUnitName: "Thành phố Hồ Chí Minh",
  secondUnitName: "Phường Sài Gòn",
  stateProvince: null,
  city: null,
  addressDetail: "12 Nguyễn Huệ",
  postalCode: null,
  isDefault: true,
};

describe("formatAddress", () => {
  it("địa chỉ Việt Nam: số nhà, phường/xã, tỉnh/thành (không ghi quốc gia)", () => {
    expect(formatAddress(base)).toBe("12 Nguyễn Huệ, Phường Sài Gòn, Thành phố Hồ Chí Minh");
  });

  it("địa chỉ quốc tế: thành phố, bang và quốc gia", () => {
    expect(
      formatAddress({
        ...base,
        countryId: 236,
        countryName: "United States",
        firstUnitName: null,
        secondUnitName: null,
        city: "Seattle",
        stateProvince: "WA",
        addressDetail: "1 Pike St",
      }),
    ).toBe("1 Pike St, Seattle, WA, United States");
  });
});
