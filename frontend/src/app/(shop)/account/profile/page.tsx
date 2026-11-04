import type { Metadata } from "next";
import { ProfileForm } from "@/features/account/profile-form";

export const metadata: Metadata = { title: "Hồ sơ" };

export default function ProfilePage() {
  return <ProfileForm />;
}
