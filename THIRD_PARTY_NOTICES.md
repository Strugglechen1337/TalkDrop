# Third-Party Notices

## OpenAI Whisper (MIT)

`src/TalkDrop.Engines/Npu/Assets/multilingual.tiktoken` and `mel_filters_80.bin` (exported from
`whisper/assets/mel_filters.npz`) come from https://github.com/openai/whisper.

Copyright (c) 2022 OpenAI. Licensed under the MIT License.

## Silero VAD (MIT)

`src/TalkDrop.Engines/Vad/silero_vad.onnx` comes from https://github.com/snakers4/silero-vad.

Copyright (c) 2020-present Silero Team. Licensed under the MIT License.

## ONNX Runtime / QNN Execution Provider

Microsoft.ML.OnnxRuntime.QNN (MIT) bundles the Qualcomm AI Engine Direct (QNN) runtime libraries,
which are subject to Qualcomm's license terms shipped with the package.

## Whisper models (downloaded at runtime, not part of this repository)

Precompiled Whisper models from Qualcomm AI Hub (https://huggingface.co/qualcomm), based on
openai/whisper checkpoints. See the model cards for license terms.
