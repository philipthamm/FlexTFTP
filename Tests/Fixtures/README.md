# Synthetic firmware fixtures

Use these files with the loopback TFTP tests. They contain generated S0 headers, sequential S1 test bytes, and S9 termination records with computed checksums. The headers use names from FlexTFTP's target path table to exercise auto path selection.

The preloader fits in one default block. The exact-block sample is 512 bytes with LF line endings and requires an empty final TFTP block at the default block size. The multi-target sample has distribution and fallback records and spans multiple blocks. The FPGA fixtures cover both supported extensions and smaller negotiated block sizes.
