import { describe, expect, it } from "vitest";
import { combinationCount, parseValueList, variantLabel, type AdminOption } from "./variant-rules";

const options: AdminOption[] = [
  {
    productOptionID: 2,
    name: "Size",
    sortOrder: 2,
    values: [
      { optionValueID: 21, value: "M", sortOrder: 1 },
      { optionValueID: 22, value: "L", sortOrder: 2 },
    ],
  },
  {
    productOptionID: 1,
    name: "Màu",
    sortOrder: 1,
    values: [
      { optionValueID: 11, value: "Đen", sortOrder: 1 },
      { optionValueID: 12, value: "Trắng", sortOrder: 2 },
      { optionValueID: 13, value: "Xám", sortOrder: 3 },
    ],
  },
];

describe("parseValueList", () => {
  it("trims, drops blanks and case-insensitive duplicates", () => {
    expect(parseValueList(" Đen, Trắng ,, đen ")).toEqual(["Đen", "Trắng"]);
  });
});

describe("variantLabel", () => {
  it("follows option order", () => {
    expect(variantLabel({ optionValues: [22, 11] }, options)).toBe("Đen / L");
  });

  it("names the default variant", () => {
    expect(variantLabel({ optionValues: [] }, [])).toBe("Mặc định");
  });
});

describe("combinationCount", () => {
  it("multiplies the selected values of every option", () => {
    expect(combinationCount(options, new Set([11, 12, 21, 22]))).toBe(4);
  });

  it("is zero while an option has no selected value", () => {
    expect(combinationCount(options, new Set([11, 12]))).toBe(0);
  });
});
