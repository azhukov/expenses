# Spec Delta

## ADDED Requirements

### Requirement: Administrators reach a users screen from settings

The client SHALL provide a users screen, reachable from the settings screen. The settings screen SHALL offer it only to an administrator. Opened by a user who is not an administrator, the users screen SHALL say that only an administrator may manage users and SHALL show no user and no way to add one.

#### Scenario: An administrator is offered the users screen

- **WHEN** an administrator opens the settings screen
- **THEN** a control leads to the users screen

#### Scenario: Another user is not offered it

- **WHEN** a user who is not an administrator opens the settings screen
- **THEN** no control leads to the users screen
- **AND** the rest of the settings screen is shown

#### Scenario: Another user opens its address

- **WHEN** a user who is not an administrator opens the users screen's address
- **THEN** the screen states that only an administrator may manage users
- **AND** no user is listed and no way to add one is offered

### Requirement: The users screen lists every user

The users screen SHALL list every user by email address, SHALL mark those who are administrators, and SHALL mark which one is the signed-in user. Where the users cannot be read, it SHALL report that and offer to try again.

#### Scenario: Users are listed

- **WHEN** `owner@example.com`, an administrator, opens the users screen and `friend@example.com` is also a user
- **THEN** both addresses are listed
- **AND** `owner@example.com` is marked as an administrator and as the signed-in user
- **AND** `friend@example.com` is marked as neither

#### Scenario: The users cannot be read

- **WHEN** the users screen is opened and the ledger cannot be reached
- **THEN** the screen reports that the ledger could not be reached
- **AND** offers to try again

### Requirement: An administrator adds a user by email address

The users screen SHALL let an administrator add a user by email address. Once added, the user SHALL be listed and the screen SHALL state that they can now sign in and offer their invitation. A rejected addition SHALL be reported beside the field in the ledger's own words where it has them, and SHALL keep what was typed.

#### Scenario: Adding a user

- **WHEN** an administrator adds `friend@example.com`
- **THEN** `friend@example.com` is listed
- **AND** the screen states that `friend@example.com` can now sign in and offers their invitation
- **AND** the field is empty

#### Scenario: Adding someone who is already a user

- **WHEN** an administrator adds `friend@example.com`, who is already a user
- **THEN** the ledger's message is shown beside the field
- **AND** the field still holds `friend@example.com`

#### Scenario: An empty address sends nothing

- **WHEN** an administrator submits the form with only spaces in the field
- **THEN** no request is sent

### Requirement: An invitation is sent from the administrator's own mail app

Every listed user other than the signed-in one SHALL have a "Send invitation" control that opens the device's mail app with a message addressed to that user, its subject and text filled in. The client SHALL NOT send the message itself, and SHALL NOT claim that one was sent. An address SHALL NOT be able to add recipients or fields to the message.

#### Scenario: Sending an invitation

- **WHEN** an administrator activates "Send invitation" for `friend@example.com`
- **THEN** the mail app is asked for a message to `friend@example.com` with the invitation's subject and text
- **AND** no request is sent to the ledger

#### Scenario: Inviting someone added earlier

- **WHEN** the users screen is opened and `friend@example.com` was added on another day
- **THEN** "Send invitation" is offered for `friend@example.com`

#### Scenario: An address with reserved characters

- **WHEN** the invitation is for `a?bcc=b&c@example.com`
- **THEN** the message has exactly that one recipient
- **AND** has no other field than the subject and the text

### Requirement: The invitation says where and how to sign in

The invitation text SHALL give the address the client is being used at, the email address the person must sign in with, and that sign-in is with Google. It SHALL mention that Google may show the site's address instead of the app's name. It SHALL contain no credential.

#### Scenario: What the invitation contains

- **WHEN** the client is used at `https://ledger.example.com` and `friend@example.com` is invited
- **THEN** the text contains `https://ledger.example.com` and `friend@example.com`
- **AND** says to choose "Sign in with Google"
- **AND** says that Google may show `ledger.example.com` instead of the app's name

### Requirement: An invitation can be copied

Beside "Send invitation" the client SHALL offer "Copy invitation", which puts the invitation's text on the clipboard and confirms it. Where the clipboard cannot be written, the client SHALL say so and show the text so that it can be selected.

#### Scenario: Copying an invitation

- **WHEN** an administrator activates "Copy invitation" for `friend@example.com`
- **THEN** the clipboard holds the invitation's text for `friend@example.com`
- **AND** the control confirms that it was copied

#### Scenario: The clipboard is unavailable

- **WHEN** an administrator activates "Copy invitation" and the clipboard cannot be written
- **THEN** the screen reports that it could not be copied
- **AND** shows the invitation's text

### Requirement: An administrator grants and revokes administrator

The users screen SHALL let an administrator grant administrator to another user and revoke it. The listing SHALL show the role the ledger holds afterwards. A rejected change SHALL be reported beside the user it concerns and SHALL leave their role shown as it was.

#### Scenario: Granting administrator

- **WHEN** an administrator grants administrator to `friend@example.com`
- **THEN** `friend@example.com` is marked as an administrator

#### Scenario: Revoking administrator

- **WHEN** `friend@example.com` is an administrator and another administrator revokes it
- **THEN** `friend@example.com` is no longer marked as an administrator

#### Scenario: A change that fails

- **WHEN** an administrator grants administrator to `friend@example.com` and the ledger cannot be reached
- **THEN** the failure is reported beside `friend@example.com`
- **AND** `friend@example.com` is not marked as an administrator

### Requirement: A user is deleted after confirmation

Deleting a user SHALL first ask for confirmation, naming their email address. Cancelling SHALL send nothing. A rejected deletion SHALL be reported in the confirmation step in the ledger's own words where it has them, and the user SHALL stay listed.

#### Scenario: Deleting a user

- **WHEN** an administrator deletes `friend@example.com` and confirms
- **THEN** `friend@example.com` is no longer listed

#### Scenario: Cancelling a deletion

- **WHEN** an administrator starts to delete `friend@example.com` and cancels
- **THEN** no request is sent
- **AND** `friend@example.com` is still listed

#### Scenario: The user owns purchases

- **WHEN** an administrator confirms deleting `friend@example.com`, who owns 3 purchases
- **THEN** the confirmation step shows the ledger's message stating that they own 3 purchases
- **AND** `friend@example.com` is still listed

### Requirement: Administrators cannot remove themselves on the users screen

The signed-in administrator's own row SHALL offer no way to delete themselves or revoke their own administrator.

#### Scenario: One's own row

- **WHEN** `owner@example.com` opens the users screen alongside another administrator
- **THEN** the row for `owner@example.com` offers neither deletion nor a change of role
- **AND** the other administrator's row offers both

### Requirement: Losing administrator does not end sign-in

Where the ledger refuses a request because the user is not an administrator, the client SHALL keep the user signed in, and the users screen SHALL state that only an administrator may manage users and SHALL stop listing users.

#### Scenario: Demoted while the users screen is open

- **WHEN** an administrator has the users screen open and another administrator revokes their administrator
- **AND** they then try to add a user
- **THEN** the screen states that only an administrator may manage users and lists no user
- **AND** they are still signed in and can return to the home screen

## MODIFIED Requirements

### Requirement: The client asks for sign-in before showing the ledger

Where a client ID is configured and the client holds no unexpired token, the client SHALL show a sign-in screen offering "Sign in with Google" and nothing from the ledger. Once signed in, it SHALL show the screen that was asked for. A refusal because the account is not allowed SHALL be reported on the sign-in screen, naming the account.

#### Scenario: A first visit asks for sign-in

- **WHEN** the client is opened with a client ID configured and no token held
- **THEN** the sign-in screen is shown
- **AND** no ledger request is sent

#### Scenario: Signing in shows the requested screen

- **WHEN** the client was opened at a purchase's screen and the user signs in
- **THEN** that purchase's screen is shown

#### Scenario: An account that is not allowed is told so

- **WHEN** the user signs in with a Google account the ledger refuses with status 403 because it is not a user
- **THEN** the sign-in screen states that this account may not use the ledger, naming the account
- **AND** offers to sign in with a different account
