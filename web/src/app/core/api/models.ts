import { components } from './schema';

type Schemas = components['schemas'];

export type Session = Schemas['SessionResponse'];
export type User = Schemas['UserResponse'];
export type UserPage = Schemas['PagedResponseOfUserResponse'];
export type Policy = Schemas['PolicyResponse'];
export type PolicyPage = Schemas['PagedResponseOfPolicyResponse'];
export type PolicyStatus = Schemas['PolicyStatus'];
export type PolicySort = Schemas['PolicySort'];
export type PolicyType = Schemas['PolicyType'];
export type Customer = Schemas['CustomerResponse'];
export type CustomerAssignment = Schemas['CustomerAssignmentResponse'];
export type CustomerAssignmentPage = Schemas['PagedResponseOfCustomerAssignmentResponse'];
export type RegisterRequest = Schemas['RegisterRequest'];

export type Role = 'Customer' | 'Agent' | 'Adjuster' | 'Admin';
export const ROLES: readonly Role[] = ['Customer', 'Agent', 'Adjuster', 'Admin'];

export const POLICY_STATUSES: readonly PolicyStatus[] = ['Draft', 'Quoted', 'Active', 'Cancelled', 'Expired'];
export const POLICY_TYPES: readonly PolicyType[] = ['Home', 'Auto', 'Travel', 'Liability'];
