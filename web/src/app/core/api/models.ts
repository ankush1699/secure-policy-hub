import { components } from './schema';

type Schemas = components['schemas'];

export type Session = Schemas['SessionResponse'];
export type User = Schemas['UserResponse'];
export type UserPage = Schemas['PagedResponseOfUserResponse'];
export type RegisterRequest = Schemas['RegisterRequest'];

export type Role = 'Customer' | 'Agent' | 'Adjuster' | 'Admin';
export const ROLES: readonly Role[] = ['Customer', 'Agent', 'Adjuster', 'Admin'];
