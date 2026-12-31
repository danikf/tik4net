namespace tik4net.Objects
{
    /// <summary>
    /// /disk — the storage devices the router sees (USB, SATA, NVMe, SD, tmpfs and file-backed disks, RAID members): slot, type,
    /// size, file system and state; with the rose-storage package also network-attached disks (NFS, SMB, iSCSI, NVMe/TCP).
    /// https://help.mikrotik.com/docs/display/ROS/Disks
    /// </summary>
    [TikEntity("/disk")]
    public class Disk
    {
        /// <summary>.id — primary key of the row.</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name — the name other menus refer to the row by.</summary>
        [TikProperty("name", WinboxLabel = "Name", MaxRouterOs = "6")]
        public TikField<string?> Name { get; set; }

        /// <summary>comment — a free-text note on the row.</summary>
        [TikProperty("comment", MinRouterOs = "7")]
        public TikField<string?> Comment { get; set; }

        /// <summary>compress — whether a file-backed disk is compressed.</summary>
        [TikProperty("compress", MinRouterOs = "7")]
        public TikField<bool?> Compress { get; set; }

        /// <summary>crypted-backend — the disk an encrypted (<c>type=crypted</c>) disk sits on.</summary>
        [TikProperty("crypted-backend", WinboxLabel = "Crypted Backend", MinRouterOs = "7")]
        public TikField<string?> CryptedBackend { get; set; }

        /// <summary>disabled — when &lt;c&gt;true&lt;/c&gt;, the row is configured but not used.</summary>
        [TikProperty("disabled", MinRouterOs = "7")]
        public TikField<bool?> Disabled { get; set; }

        /// <summary>encryption-key — the key of an encrypted disk.</summary>
        [TikProperty("encryption-key", IsSensitive = true, WinboxLabel = "Encryption Key", MinRouterOs = "7")]
        public TikField<string?> EncryptionKey { get; set; }

        /// <summary>file-offset — the offset into the backing file of a file-backed disk.</summary>
        [TikProperty("file-offset", WinboxLabel = "File Offset", MinRouterOs = "7")]
        public TikField<long?> FileOffset { get; set; }

        /// <summary>file-path — the backing file of a file-backed disk.</summary>
        [TikProperty("file-path", MinRouterOs = "7")]
        public TikField<string?> FilePath { get; set; }

        /// <summary>file-size — the size of the backing file, or <c>auto</c>.</summary>
        [TikProperty("file-size", WinboxLabel = "File Size", MinRouterOs = "7")]
        public TikField<string?> FileSize { get; set; }

        /// <summary>iscsi-address — the iSCSI target's address.</summary>
        [TikProperty("iscsi-address", WinboxLabel = "iSCSI Address", MinRouterOs = "7")]
        public TikField<string?> IscsiAddress { get; set; }

        /// <summary>iscsi-export — whether the disk is exported over iSCSI.</summary>
        [TikProperty("iscsi-export", WinboxLabel = "iSCSI Export", MinRouterOs = "7")]
        public TikField<bool?> IscsiExport { get; set; }

        /// <summary>iscsi-iqn — the iSCSI target IQN.</summary>
        [TikProperty("iscsi-iqn", WinboxLabel = "iSCSI IQN", MinRouterOs = "7")]
        public TikField<string?> IscsiIqn { get; set; }

        /// <summary>iscsi-port — the iSCSI target's port.</summary>
        [TikProperty("iscsi-port", WinboxLabel = "iSCSI Port", MinRouterOs = "7")]
        public TikField<int?> IscsiPort { get; set; }

        /// <summary>iscsi-server-iqn — the IQN the disk is exported under.</summary>
        [TikProperty("iscsi-server-iqn", WinboxLabel = "iSCSI Server IQN", MinRouterOs = "7")]
        public TikField<string?> IscsiServerIqn { get; set; }

        /// <summary>iscsi-server-port — the port the iSCSI export listens on.</summary>
        [TikProperty("iscsi-server-port", WinboxLabel = "iSCSI Server Port", MinRouterOs = "7")]
        public TikField<int?> IscsiServerPort { get; set; }

        /// <summary>media-interface — the interface media sharing (DLNA) runs on, or <c>none</c>.</summary>
        [TikProperty("media-interface", WinboxLabel = "Media Interface", MinRouterOs = "7")]
        public TikField<string?> MediaInterface { get; set; }

        /// <summary>media-sharing — whether the disk is shared as DLNA media.</summary>
        [TikProperty("media-sharing", WinboxLabel = "Media Sharing", MinRouterOs = "7")]
        public TikField<bool?> MediaSharing { get; set; }

        /// <summary>mount-filesystem — whether the disk's file system is mounted.</summary>
        [TikProperty("mount-filesystem", WinboxLabel = "Mount Filesystem", MinRouterOs = "7")]
        public TikField<bool?> MountFilesystem { get; set; }

        /// <summary>mount-point-template — the template of the mount point name.</summary>
        [TikProperty("mount-point-template", WinboxLabel = "Mount Point Template", MinRouterOs = "7")]
        public TikField<string?> MountPointTemplate { get; set; }

        /// <summary>mount-read-only — whether the file system is mounted read-only.</summary>
        [TikProperty("mount-read-only", WinboxLabel = "Mount Read Only", MinRouterOs = "7")]
        public TikField<bool?> MountReadOnly { get; set; }

        /// <summary>nfs-address — the NFS server's address.</summary>
        [TikProperty("nfs-address", WinboxLabel = "NFS Address", MinRouterOs = "7")]
        public TikField<string?> NfsAddress { get; set; }

        /// <summary>nfs-share — the NFS export to mount.</summary>
        [TikProperty("nfs-share", WinboxLabel = "NFS Share", MinRouterOs = "7")]
        public TikField<string?> NfsShare { get; set; }

        /// <summary>nfs-sharing — whether the disk is exported over NFS.</summary>
        [TikProperty("nfs-sharing", WinboxLabel = "NFS Sharing", MinRouterOs = "7")]
        public TikField<bool?> NfsSharing { get; set; }

        /// <summary>nvme-tcp-address — the NVMe/TCP target's address.</summary>
        [TikProperty("nvme-tcp-address", WinboxLabel = "NVMe TCP Address", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpAddress { get; set; }

        /// <summary>nvme-tcp-export — whether the disk is exported over NVMe/TCP.</summary>
        [TikProperty("nvme-tcp-export", WinboxLabel = "NVMe TCP Export", MinRouterOs = "7")]
        public TikField<bool?> NvmeTcpExport { get; set; }

        /// <summary>nvme-tcp-host-name — the NVMe/TCP host name.</summary>
        [TikProperty("nvme-tcp-host-name", WinboxLabel = "NVMe TCP Host Name", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpHostName { get; set; }

        /// <summary>nvme-tcp-nqn — the NVMe/TCP target NQN.</summary>
        [TikProperty("nvme-tcp-nqn", WinboxLabel = "NVMe TCP NQN", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpNqn { get; set; }

        /// <summary>nvme-tcp-password — the NVMe/TCP password.</summary>
        [TikProperty("nvme-tcp-password", IsSensitive = true, WinboxLabel = "NVMe TCP Password", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpPassword { get; set; }

        /// <summary>nvme-tcp-port — the NVMe/TCP target's port.</summary>
        [TikProperty("nvme-tcp-port", WinboxLabel = "NVMe TCP Port", MinRouterOs = "7")]
        public TikField<int?> NvmeTcpPort { get; set; }

        /// <summary>nvme-tcp-server-allow-host-name — the host allowed to use the NVMe/TCP export.</summary>
        [TikProperty("nvme-tcp-server-allow-host-name", WinboxLabel = "NVMe TCP Server Allow Host Name", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpServerAllowHostName { get; set; }

        /// <summary>nvme-tcp-server-nqn — the NQN the disk is exported under.</summary>
        [TikProperty("nvme-tcp-server-nqn", WinboxLabel = "NVMe TCP Server NQN", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpServerNqn { get; set; }

        /// <summary>nvme-tcp-server-password — the NVMe/TCP export's password.</summary>
        [TikProperty("nvme-tcp-server-password", IsSensitive = true, WinboxLabel = "NVMe TCP Server Password", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpServerPassword { get; set; }

        /// <summary>nvme-tcp-server-port — the port the NVMe/TCP export listens on.</summary>
        [TikProperty("nvme-tcp-server-port", WinboxLabel = "NVMe TCP Server Port", MinRouterOs = "7")]
        public TikField<int?> NvmeTcpServerPort { get; set; }

        /// <summary>parent — the disk a partition belongs to.</summary>
        [TikProperty("parent", DefaultValue = "", WinboxLabel = "Parent", MinRouterOs = "7")]
        public TikField<string?> Parent { get; set; }

        /// <summary>partition-number — the partition's number.</summary>
        [TikProperty("partition-number", WinboxLabel = "Partition Number", MinRouterOs = "7")]
        public TikField<int?> PartitionNumber { get; set; }

        /// <summary>partition-offset — the partition's offset, or <c>auto</c>.</summary>
        [TikProperty("partition-offset", WinboxLabel = "Partition Offset", MinRouterOs = "7")]
        public TikField<string?> PartitionOffset { get; set; }

        /// <summary>partition-size — the partition's size in bytes.</summary>
        [TikProperty("partition-size", WinboxLabel = "Partition Size", MinRouterOs = "7")]
        public TikField<long?> PartitionSize { get; set; }

        /// <summary>raid-chunk-size — the RAID chunk size.</summary>
        [TikProperty("raid-chunk-size", WinboxLabel = "RAID Chunk Size", MinRouterOs = "7")]
        public TikField<string?> RaidChunkSize { get; set; }

        /// <summary>raid-device-count — how many member disks the RAID has.</summary>
        [TikProperty("raid-device-count", WinboxLabel = "RAID Device Count", MinRouterOs = "7")]
        public TikField<long?> RaidDeviceCount { get; set; }

        /// <summary>raid-master — the RAID a member disk belongs to, or <c>none</c>.</summary>
        [TikProperty("raid-master", WinboxLabel = "RAID Master", MinRouterOs = "7")]
        public TikField<string?> RaidMaster { get; set; }

        /// <summary>raid-max-component-size — the largest member size used, or <c>none</c>.</summary>
        [TikProperty("raid-max-component-size", WinboxLabel = "RAID Max Component Size", MinRouterOs = "7")]
        public TikField<string?> RaidMaxComponentSize { get; set; }

        /// <summary>raid-member-failed — whether the member disk is marked failed.</summary>
        [TikProperty("raid-member-failed", WinboxLabel = "RAID Member Failed", MinRouterOs = "7")]
        public TikField<bool?> RaidMemberFailed { get; set; }

        /// <summary>raid-role — the member's role in its RAID (a number, or <c>spare</c>).</summary>
        [TikProperty("raid-role", WinboxLabel = "RAID Role", MinRouterOs = "7")]
        public TikField<string?> RaidRole { get; set; }

        /// <summary>raid-type — the RAID level (<c>0</c>, <c>1</c>, <c>4</c>, <c>5</c>, <c>6</c>, <c>linear</c>).</summary>
        [TikProperty("raid-type", WinboxLabel = "RAID Type", MinRouterOs = "7")]
        public TikField<string?> RaidType { get; set; }

        /// <summary>ramdisk-size — the size of a RAM disk in bytes.</summary>
        [TikProperty("ramdisk-size", MinRouterOs = "7")]
        public TikField<long?> RamdiskSize { get; set; }

        /// <summary>self-encryption-password — the password of a self-encrypting drive.</summary>
        [TikProperty("self-encryption-password", IsSensitive = true, WinboxLabel = "Self Encryption Password", MinRouterOs = "7")]
        public TikField<string?> SelfEncryptionPassword { get; set; }

        /// <summary>slot — the disk's name (<c>usb1</c>, <c>nvme1</c>, <c>sata1-part1</c>), which file paths start with.</summary>
        [TikProperty("slot", WinboxLabel = "Slot", MinRouterOs = "7")]
        public TikField<string?> Slot { get; set; }

        /// <summary>smb-address — the SMB server's address.</summary>
        [TikProperty("smb-address", WinboxLabel = "SMB Address", MinRouterOs = "7")]
        public TikField<string?> SmbAddress { get; set; }

        /// <summary>smb-encryption — whether the SMB connection is encrypted.</summary>
        [TikProperty("smb-encryption", WinboxLabel = "SMB Encryption", MinRouterOs = "7")]
        public TikField<bool?> SmbEncryption { get; set; }

        /// <summary>smb-password — the SMB password.</summary>
        [TikProperty("smb-password", IsSensitive = true, WinboxLabel = "SMB Password", MinRouterOs = "7")]
        public TikField<string?> SmbPassword { get; set; }

        /// <summary>smb-server-encryption — whether the SMB export requires encryption.</summary>
        [TikProperty("smb-server-encryption", WinboxLabel = "SMB Server Encryption", MinRouterOs = "7")]
        public TikField<bool?> SmbServerEncryption { get; set; }

        /// <summary>smb-server-password — the SMB export's password.</summary>
        [TikProperty("smb-server-password", IsSensitive = true, WinboxLabel = "SMB Server Password", MinRouterOs = "7")]
        public TikField<string?> SmbServerPassword { get; set; }

        /// <summary>smb-server-user — the SMB export's user.</summary>
        [TikProperty("smb-server-user", WinboxLabel = "SMB Server User", MinRouterOs = "7")]
        public TikField<string?> SmbServerUser { get; set; }

        /// <summary>smb-share — the SMB share to mount.</summary>
        [TikProperty("smb-share", WinboxLabel = "SMB Share", MinRouterOs = "7")]
        public TikField<string?> SmbShare { get; set; }

        /// <summary>smb-sharing — whether the disk is exported over SMB.</summary>
        [TikProperty("smb-sharing", WinboxLabel = "SMB Sharing", MinRouterOs = "7")]
        public TikField<bool?> SmbSharing { get; set; }

        /// <summary>smb-user — the SMB user.</summary>
        [TikProperty("smb-user", WinboxLabel = "SMB User", MinRouterOs = "7")]
        public TikField<string?> SmbUser { get; set; }

        /// <summary>sshfs-address — the SSHFS server's address.</summary>
        [TikProperty("sshfs-address", WinboxLabel = "SSHFS Address", MinRouterOs = "7")]
        public TikField<string?> SshfsAddress { get; set; }

        /// <summary>sshfs-password — the SSHFS password.</summary>
        [TikProperty("sshfs-password", IsSensitive = true, WinboxLabel = "SSHFS Password", MinRouterOs = "7")]
        public TikField<string?> SshfsPassword { get; set; }

        /// <summary>sshfs-path — the path on the SSHFS server.</summary>
        [TikProperty("sshfs-path", WinboxLabel = "SSHFS Path", MinRouterOs = "7")]
        public TikField<string?> SshfsPath { get; set; }

        /// <summary>sshfs-port — the SSHFS server's port.</summary>
        [TikProperty("sshfs-port", WinboxLabel = "SSHFS Port", MinRouterOs = "7")]
        public TikField<int?> SshfsPort { get; set; }

        /// <summary>sshfs-user — the SSHFS user.</summary>
        [TikProperty("sshfs-user", WinboxLabel = "SSHFS User", MinRouterOs = "7")]
        public TikField<string?> SshfsUser { get; set; }

        /// <summary>swap — whether the disk is used as swap.</summary>
        [TikProperty("swap", WinboxLabel = "Swap", MinRouterOs = "7")]
        public TikField<bool?> Swap { get; set; }

        /// <summary>tmpfs-max-size — the largest size of a tmpfs disk in bytes.</summary>
        [TikProperty("tmpfs-max-size", MinRouterOs = "7")]
        public TikField<long?> TmpfsMaxSize { get; set; }

        /// <summary>type — what kind of disk the row is (<c>hardware</c>, <c>partition</c>, <c>raid</c>, <c>tmpfs</c>, <c>nfs</c>, …).</summary>
        [TikProperty("type", WinboxLabel = "Type")]
        public TikField<string?> Type { get; set; }

        /// <summary>acquired — whether a remote disk is attached.</summary>
        [TikProperty("acquired", IsReadOnly = true, WinboxLabel = "acquired", MinRouterOs = "7")]
        public TikField<bool?> Acquired { get; private set; }

        /// <summary>block-device — the kernel block device.</summary>
        [TikProperty("block-device", IsReadOnly = true, WinboxLabel = "block device", MinRouterOs = "7")]
        public TikField<string?> BlockDevice { get; private set; }

        /// <summary>disk — the disk's name (RouterOS 6; RouterOS 7 calls it <c>slot</c>).</summary>
        [TikProperty("disk", IsReadOnly = true, WinboxLabel = "Disk", MaxRouterOs = "6")]
        public TikField<string?> DiskName { get; private set; }

        /// <summary>empty — whether the slot is empty.</summary>
        [TikProperty("empty", IsReadOnly = true, WinboxLabel = "empty", MinRouterOs = "7")]
        public TikField<bool?> Empty { get; private set; }

        /// <summary>encrypted — whether the disk is encrypted.</summary>
        [TikProperty("encrypted", IsReadOnly = true, WinboxLabel = "encrypted", MinRouterOs = "7")]
        public TikField<bool?> Encrypted { get; private set; }

        /// <summary>formatting — whether the disk is being formatted.</summary>
        [TikProperty("formatting", IsReadOnly = true, WinboxLabel = "formatting", MinRouterOs = "7")]
        public TikField<bool?> Formatting { get; private set; }

        /// <summary>free — the free space of the file system, as the router prints it.</summary>
        [TikProperty("free", IsReadOnly = true, WinboxLabel = "Free")]
        public TikField<string?> Free { get; private set; }

        /// <summary>free-inodes — the file system's free inodes.</summary>
        [TikProperty("free-inodes", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<long?> FreeInodes { get; private set; }

        /// <summary>fs — the file system (<c>ext4</c>, <c>fat32</c>, <c>btrfs</c>, …).</summary>
        [TikProperty("fs", IsReadOnly = true, WinboxLabel = "FS", MinRouterOs = "7")]
        public TikField<string?> Fs { get; private set; }

        /// <summary>fs-label — the file system's label.</summary>
        [TikProperty("fs-label", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> FsLabel { get; private set; }

        /// <summary>fs-uuid — the file system's UUID.</summary>
        [TikProperty("fs-uuid", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> FsUuid { get; private set; }

        /// <summary>fw-version — the drive's firmware version.</summary>
        [TikProperty("fw-version", IsReadOnly = true, WinboxLabel = "FW. Version", MinRouterOs = "7")]
        public TikField<string?> FwVersion { get; private set; }

        /// <summary>guid-partition-table — whether the disk has a GPT.</summary>
        [TikProperty("guid-partition-table", IsReadOnly = true, WinboxLabel = "guid partition table", MinRouterOs = "7")]
        public TikField<bool?> GuidPartitionTable { get; private set; }

        /// <summary>interface — the bus the disk is on (<c>USB</c>, <c>SATA</c>, <c>NVMe</c>, …).</summary>
        [TikProperty("interface", IsReadOnly = true, WinboxLabel = "Interface", MinRouterOs = "7")]
        public TikField<string?> Interface { get; private set; }

        /// <summary>interface-speed — the bus speed.</summary>
        [TikProperty("interface-speed", IsReadOnly = true, WinboxLabel = "Interface Speed", MinRouterOs = "7")]
        public TikField<string?> InterfaceSpeed { get; private set; }

        /// <summary>label — the disk's label (RouterOS 6; RouterOS 7: <c>fs-label</c>).</summary>
        [TikProperty("label", IsReadOnly = true, WinboxLabel = "Label", MaxRouterOs = "6")]
        public TikField<string?> Label { get; private set; }

        /// <summary>last-seen — when a removable disk was last seen.</summary>
        [TikProperty("last-seen", IsReadOnly = true, WinboxLabel = "Last Seen", MinRouterOs = "7.22")]
        public TikField<string?> LastSeen { get; private set; }

        /// <summary>model — the drive's model.</summary>
        [TikProperty("model", IsReadOnly = true, WinboxLabel = "Model", MinRouterOs = "7")]
        public TikField<string?> Model { get; private set; }

        /// <summary>mount-point — where the file system is mounted.</summary>
        [TikProperty("mount-point", IsReadOnly = true, WinboxLabel = "Mount Point", MinRouterOs = "7")]
        public TikField<string?> MountPoint { get; private set; }

        /// <summary>mounted — whether the file system is mounted.</summary>
        [TikProperty("mounted", IsReadOnly = true, WinboxLabel = "mounted", MinRouterOs = "7")]
        public TikField<bool?> Mounted { get; private set; }

        /// <summary>nvme-tcp-secret — the NVMe/TCP secret.</summary>
        [TikProperty("nvme-tcp-secret", IsSensitive = true, IsReadOnly = true, WinboxLabel = "NVMe TCP Secret", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpSecret { get; private set; }

        /// <summary>nvme-tcp-server-secret — the NVMe/TCP export's secret.</summary>
        [TikProperty("nvme-tcp-server-secret", IsSensitive = true, IsReadOnly = true, WinboxLabel = "NVMe TCP Server Secret", MinRouterOs = "7")]
        public TikField<string?> NvmeTcpServerSecret { get; private set; }

        /// <summary>partition — whether the row is a partition.</summary>
        [TikProperty("partition", IsReadOnly = true, WinboxLabel = "partition", MinRouterOs = "7")]
        public TikField<bool?> Partition { get; private set; }

        /// <summary>raid-member — whether the disk is a RAID member.</summary>
        [TikProperty("raid-member", IsReadOnly = true, WinboxLabel = "raid member", MinRouterOs = "7")]
        public TikField<bool?> RaidMember { get; private set; }

        /// <summary>raid-member-state — the member's state in its RAID.</summary>
        [TikProperty("raid-member-state", IsReadOnly = true, WinboxLabel = "RAID Member State", MinRouterOs = "7")]
        public TikField<string?> RaidMemberState { get; private set; }

        /// <summary>raid-uuid — the RAID's UUID.</summary>
        [TikProperty("raid-uuid", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> RaidUuid { get; private set; }

        /// <summary>sector-size — the sector size.</summary>
        [TikProperty("sector-size", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<int?> SectorSize { get; private set; }

        /// <summary>self-encrypted-and-locked — whether the self-encrypting drive is locked.</summary>
        [TikProperty("self-encrypted-and-locked", IsReadOnly = true, WinboxLabel = "self encrypted and locked", MinRouterOs = "7.22")]
        public TikField<bool?> SelfEncryptedAndLocked { get; private set; }

        /// <summary>self-encryption-enabled — whether drive self-encryption is on.</summary>
        [TikProperty("self-encryption-enabled", IsReadOnly = true, WinboxLabel = "self encryption enabled", MinRouterOs = "7.22")]
        public TikField<bool?> SelfEncryptionEnabled { get; private set; }

        /// <summary>self-encryption-supported — whether the drive supports self-encryption.</summary>
        [TikProperty("self-encryption-supported", IsReadOnly = true, WinboxLabel = "self encryption supported", MinRouterOs = "7.22")]
        public TikField<bool?> SelfEncryptionSupported { get; private set; }

        /// <summary>serial — the drive's serial number.</summary>
        [TikProperty("serial", IsReadOnly = true, WinboxLabel = "Serial", MinRouterOs = "7")]
        public TikField<string?> Serial { get; private set; }

        /// <summary>size — the disk's size, as the router prints it.</summary>
        [TikProperty("size", IsReadOnly = true, WinboxLabel = "Size")]
        public TikField<string?> Size { get; private set; }

        /// <summary>slot-default — the slot's original name.</summary>
        [TikProperty("slot-default", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<string?> SlotDefault { get; private set; }

        /// <summary>sshfs-local-user — the local user an SSHFS mount runs as.</summary>
        [TikProperty("sshfs-local-user", IsReadOnly = true, WinboxLabel = "SSHFS Local User", MinRouterOs = "7")]
        public TikField<string?> SshfsLocalUser { get; private set; }

        /// <summary>state — the disk's state.</summary>
        [TikProperty("state", IsReadOnly = true, WinboxLabel = "State", MinRouterOs = "7")]
        public TikField<string?> State { get; private set; }

        /// <summary>swap-enabled — whether swap is in use on the disk.</summary>
        [TikProperty("swap-enabled", IsReadOnly = true, WinboxLabel = "swap enabled", MinRouterOs = "7")]
        public TikField<bool?> SwapEnabled { get; private set; }

        /// <summary>tcg-opal-self-encryption-enabled — whether TCG Opal self-encryption is on.</summary>
        [TikProperty("tcg-opal-self-encryption-enabled", IsReadOnly = true, WinboxLabel = "tcg opal self encryption enabled", MinRouterOs = "7", MaxRouterOs = "7.21")]
        public TikField<bool?> TcgOpalSelfEncryptionEnabled { get; private set; }

        /// <summary>tcg-opal-self-encryption-supported — whether the drive supports TCG Opal.</summary>
        [TikProperty("tcg-opal-self-encryption-supported", IsReadOnly = true, WinboxLabel = "tcg opal self encryption supported", MinRouterOs = "7", MaxRouterOs = "7.21")]
        public TikField<bool?> TcgOpalSelfEncryptionSupported { get; private set; }

        /// <summary>temperature — the drive's temperature.</summary>
        [TikProperty("temperature", IsReadOnly = true, WinboxLabel = "Temperature", MinRouterOs = "7")]
        public TikField<string?> Temperature { get; private set; }

        /// <summary>total-inodes — the file system's inode count.</summary>
        [TikProperty("total-inodes", IsReadOnly = true, MinRouterOs = "7")]
        public TikField<long?> TotalInodes { get; private set; }

        /// <summary>use — how much of the file system is used, in percent.</summary>
        [TikProperty("use", IsReadOnly = true, WinboxLabel = "Use", MinRouterOs = "7")]
        public TikField<int?> Use { get; private set; }

        /// <inheritdoc/>
        public override string? ToString() => Slot.Value;
    }
}
