export type UserRole = 'Admin' | 'Doctor';

export interface LoginDto {
  email: string;
  password: string;
}

export interface RegisterDto {
  name: string;
  email: string;
  phoneNumber: string;
  password: string;
}

export interface AuthResponseDto {
  userId: number;
  name: string;
  email: string;
  role: UserRole;
  token: string;
  expiryDate: string;
}

export interface UserDto {
  userId: number;
  name: string;
  email: string;
  phoneNumber: string;
  role: UserRole;
  isActive: boolean;
  createdDate: string;
}

export interface AuthSession {
  userId: number;
  name: string;
  email: string;
  role: UserRole;
  token: string;
  exp?: number;
}
