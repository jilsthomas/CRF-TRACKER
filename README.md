# CRF Tracker Module

## Overview
The CRF Tracker is a role-based workflow management system designed to manage Change Request Forms (CRFs) from initiation to closure. It ensures structured approvals, transparent tracking, and efficient collaboration across departments.

## Key Features
- Create new CRFs or update existing CRFs
- Role-based approval workflow
- Draft and resubmission support
- Bug tracking and UAT handling
- Step-wise status tracking with progress bar
- Role-specific dashboards
- Comprehensive reporting system
- Admin-controlled role management

## Workflow Summary
1. **CRF Creation**
   - Created by User, Department Head, Team Lead, Developer, or Tester
   - Can be saved as Draft or Submitted

2. **Department Head Review**
   - Approve, Reject, Return, or Recommend
   - Auto-recommended if created by Department Head

3. **CTO Review**
   - Approve, Reject, or Return
   - On approval, assigns Team Lead

4. **Team Lead Execution**
   - Assigns Developers, Testers, and target dates

5. **Development Phase**
   - Developer completes development
   - Marks Development Completed

6. **Testing & UAT**
   - Tester reports bugs or skips to UAT
   - Bug fixing loop supported
   - UAT Completed after final validation

7. **Closure**
   - Team Lead closes the CRF after confirmation

## Reporting
- Users: Own CRFs only
- Department Heads: Department CRFs
- CTO: All CRFs
- Team Leads, Developers, Testers: Involved CRFs only

## Tracking & Audit
- Detailed CRF timeline
- Step status bar for real-time progress tracking
- Complete action history available in CRF details page

## Admin Panel
- Assign roles to users
- Manage access and permissions
