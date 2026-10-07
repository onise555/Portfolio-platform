/**
 * The account vocabulary in words: UserRole and UserStatus as the API names them, and what each
 * role may do. Shared by the account screen and the users list so a role reads the same on both.
 */

/** UserRole on the server, in its order. The API refuses anything else as `user.role`. */
export const ROLES = ['Administrator', 'Owner', 'Collaborator'] as const;

const ROLE_ABOUT: Record<string, string> = {
  Administrator: 'manages the accounts and the instance, and can do everything an owner can',
  Owner: 'owns a portfolio and edits everything in it',
  Collaborator: 'helps on a portfolio someone else owns'
};

const STATUS: Record<string, string> = { Active: 'Active', Suspended: 'Suspended', Deleted: 'Deleted' };

export function roleLabel(role: string): string {
  return ROLE_ABOUT[role] ? role : words(role);
}

export function roleAbout(role: string): string {
  return ROLE_ABOUT[role] ?? '';
}

export function statusLabel(status: string): string {
  return STATUS[status] ?? words(status);
}

/** "SomeNewValue" as "Some new value", for a value the build does not know yet. */
function words(value: string): string {
  const s = value.replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase();
  return s.charAt(0).toUpperCase() + s.slice(1);
}
